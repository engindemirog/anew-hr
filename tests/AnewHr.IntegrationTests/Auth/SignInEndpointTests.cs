using System.Net;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Auth;

/// <summary>Spec 0002, AC-4.</summary>
[Trait("Category", "Integration")]
public sealed class SignInEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Sign_in_ignores_email_case_and_spaces()
    {
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync(email: "Ada@Acme.test");

        ApiResult signedIn = await api.SignInFullyAsync("  aDA@ACME.TEST "); // through enrolment (spec 0004)

        signedIn.Status.ShouldBe(HttpStatusCode.OK);
        signedIn.SessionCookie.ShouldNotBeNullOrEmpty();
        signedIn.Body.ShouldNotContain(signedIn.SessionCookie!); // the session token travels only in the cookie
        (await api.MeAsync(signedIn.AccessToken)).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_answer_identically()
    {
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync(email: "ada@acme.test");

        ApiResult wrongPassword = await api.SignInAsync("ada@acme.test", "not the password at all");
        ApiResult unknownEmail = await api.SignInAsync("nobody@acme.test", "not the password at all");

        wrongPassword.Status.ShouldBe(HttpStatusCode.Unauthorized);
        unknownEmail.Status.ShouldBe(wrongPassword.Status);
        WithoutTraceId(unknownEmail).ShouldBe(WithoutTraceId(wrongPassword)); // the per-request trace id is the only difference
        wrongPassword.Code.ShouldBe("auth.invalid-credentials");
        wrongPassword.SessionCookie.ShouldBeNull();
    }

    [Fact]
    public async Task Parallel_wrong_attempts_cannot_pass_the_lock()
    {
        // Review round 1, H-1: parallel attempts used to read the same count and lose updates.
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync(email: "ada@acme.test");

        foreach (string email in new[] { "ada@acme.test", "nobody@acme.test" })
        {
            ApiResult[] answers = await Task.WhenAll(
                Enumerable.Range(0, 10).Select(_ => api.SignInAsync(email, "not the password at all")));

            answers.ShouldAllBe(a => a.Status == HttpStatusCode.Unauthorized || a.Status == HttpStatusCode.Locked);
            answers.Count(a => a.Status == HttpStatusCode.Unauthorized).ShouldBeLessThanOrEqualTo(5);
            ApiResult afterwards = await api.SignInAsync(email, AuthApi.StrongPassword);
            afterwards.Status.ShouldBe(HttpStatusCode.Locked);
            afterwards.Code.ShouldBe("auth.locked");
        }
    }

    [Fact]
    public async Task Overlong_email_is_refused_as_invalid_input_not_a_server_error()
    {
        // Review round 1, L-2: an e-mail over 254 characters used to fail in the database with 500.
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();

        ApiResult refused = await api.SignInAsync(new string('a', 250) + "@acme.test", "not the password at all");

        refused.Status.ShouldBe(HttpStatusCode.BadRequest);
    }

    private static string WithoutTraceId(ApiResult result) =>
        string.Join(",", result.Json.EnumerateObject().Where(p => p.Name != "traceId").Select(p => $"{p.Name}={p.Value}"));
}
