using System.Net;
using System.Text.Json;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Tenancy;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AnewHr.IntegrationTests.Users;

/// <summary>Spec 0007 through the API: AC-1, AC-2, AC-3, AC-4 (refusals), AC-5, AC-6.</summary>
[Trait("Category", "Integration")]
public sealed class SecondFactorResetEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(AnewHrApiFactory Factory, AuthApi Api, string Admin, Guid TenantId)> InstallAsync(string connectionString)
    {
        var factory = new AnewHrApiFactory(connectionString, migrate: true);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();
        string admin = (await api.SignInFullyAsync("ada@acme.test")).AccessToken;
        return (factory, api, admin, await TestTenants.SetupTenantIdAsync(factory));
    }

    private static string[] RecoveryCodesOf(ApiResult confirmed) =>
        confirmed.Json.GetProperty("recoveryCodes").EnumerateArray().Select(c => c.GetString()!).ToArray();

    private static string StageOf(ApiResult signedIn) => signedIn.Json.GetProperty("stage").GetString()!;

    private static (bool On, bool Required) SecondFactorIn(ApiResult details) =>
        (details.Json.GetProperty("secondFactorOn").GetBoolean(), details.Json.GetProperty("secondFactorRequired").GetBoolean());

    /// <summary>An optional role switches the second factor on from My security (spec 0004, AC-7).</summary>
    private static async Task<(string Key, string[] RecoveryCodes)> SwitchOnAsync(AuthApi api, string email)
    {
        string token = (await api.SignInAsync(email)).AccessToken;
        string key = (await api.StartEnrolmentAsync(token)).Json.GetProperty("key").GetString()!;
        ApiResult confirmed = await api.ConfirmEnrolmentAsync(token, TotpClock.CodeNow(key, TimeProvider.System));
        confirmed.Status.ShouldBe(HttpStatusCode.OK);
        return (key, RecoveryCodesOf(confirmed));
    }

    private static Task<(int Factors, int Codes)> StoredAsync(AnewHrApiFactory factory, Guid userId) =>
        TestTenants.QueryAsync(factory, async c => (
            await c.SecondFactors.IgnoreQueryFilters().CountAsync(f => f.UserId == userId, Ct),
            await c.RecoveryCodes.IgnoreQueryFilters().CountAsync(r => r.UserId == userId, Ct)));

    private static Task<List<UserChangeRecord>> ResetRecordsAsync(AnewHrApiFactory factory) =>
        TestTenants.QueryAsync(factory, c => c.UserChangeRecords.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.Kind == UserChangeKind.SecondFactorReset).ToListAsync(Ct));

    [Fact]
    public async Task After_a_reset_old_codes_and_recovery_codes_are_refused_and_details_show_off()
    {
        // AC-1 and AC-3 for a mandatory role: the next sign-in reaches only enrolment, which gives a new key
        // and 10 new recovery codes; the old key and the old recovery codes never sign in again.
        (AnewHrApiFactory factory, AuthApi api, string admin, Guid tenantId) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        User hana = await TestTenants.AddUserAsync(factory, tenantId, "Hana", "hana@acme.test", Role.HrManager);
        string[] oldCodes = RecoveryCodesOf(await api.SignInFullyAsync("hana@acme.test"));
        string oldKey = api.KeyOf("hana@acme.test");
        SecondFactorIn(await api.UserAsync(admin, hana.Id)).ShouldBe((true, true));

        ApiResult reset = await api.ResetSecondFactorAsync(admin, hana.Id);

        reset.Status.ShouldBe(HttpStatusCode.NoContent);
        SecondFactorIn(await api.UserAsync(admin, hana.Id)).ShouldBe((false, true));
        (await StoredAsync(factory, hana.Id)).ShouldBe((0, 0));

        ApiResult next = await api.SignInAsync("hana@acme.test");
        StageOf(next).ShouldBe("PendingEnrolment");
        (await api.UsersAsync(next.AccessToken)).Code.ShouldBe("auth.second-factor-required");
        ApiResult reenrolled = await api.SignInFullyAsync("hana@acme.test");
        string[] newCodes = RecoveryCodesOf(reenrolled);
        newCodes.Distinct().Count().ShouldBe(10);
        newCodes.ShouldNotContain(c => oldCodes.Contains(c));
        api.KeyOf("hana@acme.test").ShouldNotBe(oldKey);

        string pending = (await api.SignInAsync("hana@acme.test")).AccessToken;
        (await api.VerifyCodeAsync(pending, code: TotpClock.CodeNow(oldKey, TimeProvider.System))).Code.ShouldBe("auth.invalid-code");
        (await api.VerifyCodeAsync(pending, recoveryCode: oldCodes[0])).Code.ShouldBe("auth.invalid-code");
        (await api.VerifyCodeAsync(pending, recoveryCode: newCodes[0])).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_deactivated_users_second_factor_can_be_reset_before_reactivation()
    {
        (AnewHrApiFactory factory, AuthApi api, string admin, Guid tenantId) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        User bo = await TestTenants.AddUserAsync(factory, tenantId, "Bo", "bo@acme.test", Role.Admin);
        await api.SignInFullyAsync("bo@acme.test");
        (await api.DeactivateAsync(admin, bo.Id)).Status.ShouldBe(HttpStatusCode.NoContent);

        (await api.ResetSecondFactorAsync(admin, bo.Id)).Status.ShouldBe(HttpStatusCode.NoContent);
        (await api.ReactivateAsync(admin, bo.Id)).Status.ShouldBe(HttpStatusCode.OK);

        StageOf(await api.SignInAsync("bo@acme.test")).ShouldBe("PendingEnrolment");
        (await api.UserAsync(admin, bo.Id)).Json.GetProperty("role").GetString().ShouldBe("Admin", "a reset keeps the role");
    }

    [Fact]
    public async Task After_a_reset_another_role_signs_in_with_the_password_and_can_switch_it_on_again()
    {
        // AC-3 for an optional role.
        (AnewHrApiFactory factory, AuthApi api, string admin, Guid tenantId) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        User tom = await TestTenants.AddUserAsync(factory, tenantId, "Tom", "tom@acme.test", Role.Employee);
        await SwitchOnAsync(api, "tom@acme.test");
        StageOf(await api.SignInAsync("tom@acme.test")).ShouldBe("PendingSecondFactor");
        SecondFactorIn(await api.UserAsync(admin, tom.Id)).ShouldBe((true, false));

        (await api.ResetSecondFactorAsync(admin, tom.Id)).Status.ShouldBe(HttpStatusCode.NoContent);

        ApiResult next = await api.SignInAsync("tom@acme.test");
        StageOf(next).ShouldBe("Complete");
        (await api.MeAsync(next.AccessToken)).Status.ShouldBe(HttpStatusCode.OK);
        (await SwitchOnAsync(api, "tom@acme.test")).RecoveryCodes.Length.ShouldBe(10);
        StageOf(await api.SignInAsync("tom@acme.test")).ShouldBe("PendingSecondFactor");
    }

    [Fact]
    public async Task A_reset_ends_every_session_of_that_user_only()
    {
        // AC-2, a sign-in waiting for its code included.
        (AnewHrApiFactory factory, AuthApi api, string admin, Guid tenantId) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        User tom = await TestTenants.AddUserAsync(factory, tenantId, "Tom", "tom@acme.test", Role.HrManager);
        await TestTenants.AddUserAsync(factory, tenantId, "Eve", "eve@acme.test", Role.Employee);
        ApiResult phone = await api.SignInFullyAsync("tom@acme.test");
        ApiResult laptop = await api.SignInFullyAsync("tom@acme.test");
        ApiResult waitingForCode = await api.SignInAsync("tom@acme.test");
        StageOf(waitingForCode).ShouldBe("PendingSecondFactor");
        ApiResult eve = await api.SignInAsync("eve@acme.test");

        (await api.ResetSecondFactorAsync(admin, tom.Id)).Status.ShouldBe(HttpStatusCode.NoContent);

        foreach (ApiResult session in new[] { phone, laptop })
        {
            (await api.MeAsync(session.AccessToken)).Code.ShouldBe("auth.session-ended");
            (await api.ContinueAsync(session.SessionCookie)).Status.ShouldBe(HttpStatusCode.Unauthorized);
        }

        ApiResult code = await api.VerifyCodeAsync(waitingForCode.AccessToken, code: TotpClock.CodeNow(api.KeyOf("tom@acme.test"), TimeProvider.System));
        code.Status.ShouldBe(HttpStatusCode.Unauthorized);
        code.Code.ShouldBe("auth.session-ended");
        (await api.MeAsync(eve.AccessToken)).Status.ShouldBe(HttpStatusCode.OK);
        (await api.MeAsync(admin)).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refused_resets_change_nothing_and_write_no_record()
    {
        // AC-4: own second factor, a second factor that is off, one whose enrolment was never completed.
        (AnewHrApiFactory factory, AuthApi api, string admin, Guid tenantId) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        Guid adminId = (await TestTenants.QueryAsync(factory, c => c.Users.IgnoreQueryFilters().SingleAsync(Ct))).Id;
        User tom = await TestTenants.AddUserAsync(factory, tenantId, "Tom", "tom@acme.test", Role.Employee);
        User hana = await TestTenants.AddUserAsync(factory, tenantId, "Hana", "hana@acme.test", Role.HrManager);
        string hanasPending = (await api.SignInAsync("hana@acme.test")).AccessToken;
        (await api.StartEnrolmentAsync(hanasPending)).Status.ShouldBe(HttpStatusCode.OK); // started, never confirmed

        ApiResult own = await api.ResetSecondFactorAsync(admin, adminId);
        ApiResult off = await api.ResetSecondFactorAsync(admin, tom.Id);
        ApiResult pending = await api.ResetSecondFactorAsync(admin, hana.Id);

        (own.Status, own.Code).ShouldBe((HttpStatusCode.Conflict, "users.self-change"));
        (off.Status, off.Code).ShouldBe((HttpStatusCode.Conflict, "second-factor.off"));
        (pending.Status, pending.Code).ShouldBe((HttpStatusCode.Conflict, "second-factor.off"));
        (await StoredAsync(factory, adminId)).Factors.ShouldBe(1);
        (await StoredAsync(factory, hana.Id)).Factors.ShouldBe(1);
        (await api.MeAsync(admin)).Status.ShouldBe(HttpStatusCode.OK);
        (await ResetRecordsAsync(factory)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Every_other_role_is_refused_the_reset()
    {
        // AC-5.
        (AnewHrApiFactory factory, AuthApi api, string admin, Guid tenantId) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        User target = await TestTenants.AddUserAsync(factory, tenantId, "Tom", "tom@acme.test", Role.HrManager);
        await api.SignInFullyAsync("tom@acme.test");

        foreach (Role role in new[] { Role.HrManager, Role.HrSpecialist, Role.HiringManager, Role.Employee })
        {
            string email = $"{role.ToString().ToLowerInvariant()}@acme.test";
            await TestTenants.AddUserAsync(factory, tenantId, role.ToString(), email, role);
            string token = (await api.SignInFullyAsync(email)).AccessToken;

            ApiResult refused = await api.ResetSecondFactorAsync(token, target.Id);

            refused.Status.ShouldBe(HttpStatusCode.Forbidden, $"{role} must be refused");
        }

        (await StoredAsync(factory, target.Id)).Factors.ShouldBe(1);
        (await ResetRecordsAsync(factory)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_user_of_another_organization_is_not_found_and_keeps_their_second_factor()
    {
        // AC-5 (S4, BR-09): exactly the answer an unknown id gets.
        (AnewHrApiFactory factory, AuthApi api, string admin, Guid _) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        Tenant globex = await TestTenants.AddTenantAsync(factory, "Globex");
        User gus = await TestTenants.AddUserAsync(factory, globex.Id, "Gus", "gus@globex.test", Role.Admin);
        await api.SignInFullyAsync("gus@globex.test");

        ApiResult stranger = await api.ResetSecondFactorAsync(admin, gus.Id);
        ApiResult unknown = await api.ResetSecondFactorAsync(admin, Guid.NewGuid());

        (stranger.Status, stranger.Code).ShouldBe((HttpStatusCode.NotFound, "not-found"));
        (unknown.Status, unknown.Code).ShouldBe((stranger.Status, stranger.Code));
        JsonDocument.Parse(stranger.Body).RootElement.GetProperty("title").GetString()
            .ShouldBe(JsonDocument.Parse(unknown.Body).RootElement.GetProperty("title").GetString());
        (await StoredAsync(factory, gus.Id)).ShouldBe((1, 10));
        (await ResetRecordsAsync(factory)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Each_reset_writes_one_record_and_a_refused_one_none()
    {
        // AC-6.
        (AnewHrApiFactory factory, AuthApi api, string admin, Guid tenantId) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        Guid adminId = (await TestTenants.QueryAsync(factory, c => c.Users.IgnoreQueryFilters().SingleAsync(Ct))).Id;
        User hana = await TestTenants.AddUserAsync(factory, tenantId, "Hana", "hana@acme.test", Role.HrManager);
        await api.SignInFullyAsync("hana@acme.test");

        (await api.ResetSecondFactorAsync(admin, hana.Id)).Status.ShouldBe(HttpStatusCode.NoContent);
        (await api.ResetSecondFactorAsync(admin, hana.Id)).Code.ShouldBe("second-factor.off");

        UserChangeRecord record = (await ResetRecordsAsync(factory)).ShouldHaveSingleItem();
        (record.UserId, record.ActorUserId, record.TenantId, record.OldRole, record.NewRole).ShouldBe((hana.Id, adminId, tenantId, (Role?)null, (Role?)null));
        record.At.ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddMinutes(-5));
    }
}
