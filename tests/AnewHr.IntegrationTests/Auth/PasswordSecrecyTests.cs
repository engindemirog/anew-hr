using AnewHr.IntegrationTests.Support;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace AnewHr.IntegrationTests.Auth;

/// <summary>Spec 0002, AC-11: no response, log line or stored value holds a readable password.</summary>
[Trait("Category", "Integration")]
public sealed class PasswordSecrecyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Password = "Unmistakable-Pa55phrase-7319"; // gitleaks:allow test fixture, not a credential
    private const string WrongPassword = "Unmistakable-Wrong-8642"; // gitleaks:allow test fixture, not a credential

    [Fact]
    public void Request_types_that_carry_a_password_never_print_it()
    {
        // Review round 1, I-1: a positional record prints every member, the password included.
        object[] carriers =
        [
            new AnewHr.WebAPI.Controllers.SignInRequest("ada@acme.test", Password),
            new AnewHr.Application.Features.Auth.Commands.SignIn.SignInCommand("ada@acme.test", Password),
            new AnewHr.Application.Features.Setup.Commands.RunSetup.RunSetupCommand("Acme", "Ada Admin", "ada@acme.test", Password),
        ];

        carriers.ShouldAllBe(carrier => !carrier.ToString()!.Contains(Password));
    }

    [Fact]
    public async Task Log_capture_sees_every_level_the_host_can_write()
    {
        var logs = new CapturingLoggerProvider();
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), logs: logs);
        var logger = factory.Services.GetRequiredService<ILoggerFactory>().CreateLogger("AnewHr.Probe");

        logger.LogTrace("trace-marker");
        logger.LogDebug("debug-marker");

        logs.Lines.ShouldContain(line => line.Contains("trace-marker"));
        logs.Lines.ShouldContain(line => line.Contains("debug-marker"));
    }

    [Fact]
    public async Task Passwords_appear_in_no_response_log_or_stored_value()
    {
        var logs = new CapturingLoggerProvider();
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true, logs: logs);
        var api = new AuthApi(factory.CreateApiClient());

        var responses = new List<ApiResult>
        {
            await api.SetupAsync(password: Password),
            await api.SetupAsync(password: Password), // refused: conflict
            await api.SetupAsync("Other", "Bob", "bad email", "short"), // refused: validation
            await api.SignInAsync("ada@acme.test", WrongPassword),
            await api.SignInAsync("ada@acme.test", Password),
        };
        responses.Add(await api.MeAsync(responses[^1].AccessToken));
        responses.Add(await api.UsersAsync(responses[^2].AccessToken));

        foreach (string secret in new[] { Password, WrongPassword, "short" })
        {
            responses.ShouldAllBe(r => !r.Body.Contains(secret));
            logs.Lines.ShouldNotBeEmpty();
            logs.Lines.ShouldAllBe(line => !line.Contains(secret));
        }

        string stored = await TestTenants.QueryAsync(factory, c => c.Users.IgnoreQueryFilters().Select(u => u.PasswordHash!).SingleAsync(TestContext.Current.CancellationToken));
        stored.ShouldNotContain(Password);
        Convert.FromBase64String(stored)[0].ShouldBe((byte)0x01); // ASP.NET Core v3 format: PBKDF2 with salt
        new PasswordHasher<object>().VerifyHashedPassword(new object(), stored, Password).ShouldNotBe(PasswordVerificationResult.Failed);
    }
}
