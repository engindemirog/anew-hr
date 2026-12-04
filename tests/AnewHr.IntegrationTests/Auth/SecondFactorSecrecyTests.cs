using AnewHr.Application.Common.Security;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.IntegrationTests.Auth;

/// <summary>Spec 0004, AC-8: after enrolment no response, log line or stored value holds the secret or a recovery code.</summary>
[Trait("Category", "Integration")]
public sealed class SecondFactorSecrecyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);

    [Fact]
    public void Request_types_that_carry_a_code_never_print_it()
    {
        object[] carriers =
        [
            new AnewHr.WebAPI.Controllers.SecondFactorCodeRequest("123456", "0A1B2-C3D4E"),
            new AnewHr.WebAPI.Controllers.CodeRequest("123456"),
            new AnewHr.WebAPI.Controllers.EnrolmentConfirmedResponse(["0A1B2-C3D4E"], null, null, null),
            new AnewHr.Application.Features.Auth.Commands.VerifySecondFactor.VerifySecondFactorCommand("123456", "0A1B2-C3D4E"),
            new AnewHr.Application.Features.SecondFactors.Commands.ConfirmEnrolment.ConfirmEnrolmentCommand("123456"),
            new AnewHr.Application.Features.SecondFactors.Commands.DisableSecondFactor.DisableSecondFactorCommand("123456"),
            new AnewHr.Application.Features.SecondFactors.Commands.StartEnrolment.StartEnrolmentResponse("GEZDGNBVGY3TQOJQ", "otpauth://x", "<svg/>"),
        ];

        carriers.ShouldAllBe(c => !c.ToString()!.Contains("123456") && !c.ToString()!.Contains("0A1B2") && !c.ToString()!.Contains("GEZDGNBV"));
    }

    [Fact]
    public async Task Secret_and_recovery_codes_appear_in_no_later_response_log_or_stored_value()
    {
        var logs = new CapturingLoggerProvider();
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true, timeProvider: _time, logs: logs);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync(email: "ada@acme.test");
        ApiResult enrolled = await api.SignInFullyAsync("ada@acme.test", _time);
        string key = api.KeyOf("ada@acme.test");
        string[] recoveryCodes = [.. enrolled.Json.GetProperty("recoveryCodes").EnumerateArray().Select(c => c.GetString()!)];

        _time.Advance(TimeSpan.FromMinutes(1));
        ApiResult again = await api.SignInFullyAsync("ada@acme.test", _time);
        ApiResult[] later =
        [
            again,
            await api.VerifyCodeAsync((await api.SignInAsync("ada@acme.test")).AccessToken, recoveryCode: recoveryCodes[0]),
            await api.SecondFactorStatusAsync(again.AccessToken),
            await api.StartEnrolmentAsync(again.AccessToken),
            await api.MeAsync(again.AccessToken),
            await api.ContinueAsync(again.SessionCookie),
        ];

        string secretHex = Convert.ToHexString(TotpClock.SecretOf(key));
        string secretBase64 = Convert.ToBase64String(TotpClock.SecretOf(key));
        string[] readable = [key, secretHex, secretBase64, .. recoveryCodes, .. recoveryCodes.Select(c => c.Replace("-", string.Empty, StringComparison.Ordinal))];
        logs.Lines.ShouldNotBeEmpty();
        foreach (string value in readable)
        {
            later.ShouldAllBe(r => !r.Body.Contains(value, StringComparison.OrdinalIgnoreCase));
            logs.Lines.ShouldAllBe(line => !line.Contains(value, StringComparison.OrdinalIgnoreCase));
        }

        using IServiceScope scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AnewHr.Persistence.Contexts.AnewHrDbContext>();
        string storedSecret = await context.SecondFactors.IgnoreQueryFilters().Select(f => f.ProtectedSecret).SingleAsync(TestContext.Current.CancellationToken);
        string[] storedHashes = await context.RecoveryCodes.IgnoreQueryFilters().Select(c => c.Hash).ToArrayAsync(TestContext.Current.CancellationToken);
        storedSecret.ShouldStartWith("k1.");
        Convert.FromBase64String(storedSecret[3..]).AsSpan().IndexOf(TotpClock.SecretOf(key)).ShouldBe(-1); // ciphertext, not the secret
        foreach (string value in readable)
        {
            storedSecret.ShouldNotContain(value, Case.Insensitive);
            storedHashes.ShouldAllBe(h => !h.Contains(value, StringComparison.OrdinalIgnoreCase));
        }

        IRecoveryCodeFactory hashing = scope.ServiceProvider.GetRequiredService<IRecoveryCodeFactory>();
        Guid userId = await context.Users.IgnoreQueryFilters().Select(u => u.Id).SingleAsync(TestContext.Current.CancellationToken);
        storedHashes.ShouldBe(recoveryCodes.Select(c => hashing.HashOf(userId, c)), ignoreOrder: true);
    }
}
