using AnewHr.IntegrationTests.Support;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.Users;

/// <summary>Spec 0005, AC-11 (and AC-10: no record holds a password or a link): the link is readable once.</summary>
[Trait("Category", "Integration")]
public sealed class SetupLinkSecrecyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Password = "Unmistakable-Setup-Pa55-4417"; // gitleaks:allow test fixture, not a credential

    [Fact]
    public void Types_that_carry_the_link_or_the_password_never_print_them()
    {
        const string token = "Unmistakable-Setup-Link-Token-0005"; // gitleaks:allow test fixture, not a credential
        object[] carriers =
        [
            new AnewHr.WebAPI.Controllers.SetPasswordRequest(token, Password, Password),
            new AnewHr.Application.Features.SetupLinks.Commands.SetPassword.SetPasswordCommand(token, Password, Password),
            new AnewHr.Application.Features.Users.IssuedSetupLink(Guid.NewGuid(), token, DateTimeOffset.UtcNow),
            new AnewHr.Application.Common.Security.SetupLinkToken(token, "hash"),
        ];

        carriers.ShouldAllBe(carrier => !carrier.ToString()!.Contains(token) && !carrier.ToString()!.Contains(Password));
    }

    [Fact]
    public async Task The_link_appears_in_no_later_response_log_line_or_stored_value()
    {
        var logs = new CapturingLoggerProvider();
        string connectionString = postgres.NewInstallation();
        await using var factory = new AnewHrApiFactory(connectionString, migrate: true, logs: logs);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();
        string admin = (await api.SignInFullyAsync("ada@acme.test")).AccessToken;

        ApiResult added = await api.AddUserAsync(admin, "Rita", "rita@acme.test");
        Guid rita = added.Json.GetProperty("userId").GetGuid();
        ApiResult reissued = await api.IssueSetupLinkAsync(admin, rita);
        string[] tokens = [added.Json.GetProperty("token").GetString()!, reissued.Json.GetProperty("token").GetString()!];
        var later = new List<ApiResult>
        {
            await api.SetPasswordAsync(tokens[0], Password), // replaced: refused
            await api.SetPasswordAsync(tokens[1], "short"), // refused: validation
            await api.SetPasswordAsync(tokens[1], Password),
            await api.SetPasswordAsync(tokens[1], Password), // used: refused
            await api.UsersAsync(admin),
            await api.UserAsync(admin, rita),
            await api.DeactivateAsync(admin, rita),
            await api.ReactivateAsync(admin, rita),
        };

        later.Select(r => r.Body).ShouldNotBeEmpty();
        string[] secrets = [.. tokens, Password];
        foreach (string secret in secrets)
        {
            later.ShouldAllBe(r => !r.Body.Contains(secret));
            reissued.Body.ShouldNotContain(tokens[0]);
            logs.Lines.ShouldNotBeEmpty();
            logs.Lines.ShouldAllBe(line => !line.Contains(secret));
        }

        // Read as the owner identity, which reads every table (the application identity has no right on the
        // migration history, spec 0012): the dump sees strictly more than before.
        string everything = await DumpAsync(TestIdentities.OwnerOf(connectionString));
        everything.ShouldContain("rita@acme.test"); // the dump does see the stored rows
        foreach (string secret in secrets)
        {
            everything.ShouldNotContain(secret);
        }
    }

    /// <summary>Every row of every table of the installation, as text.</summary>
    private static async Task<string> DumpAsync(string connectionString)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        var tables = new List<string>();
        await using (var list = new NpgsqlCommand("SELECT tablename FROM pg_tables WHERE schemaname = 'public'", connection))
        await using (NpgsqlDataReader reader = await list.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                tables.Add(reader.GetString(0));
            }
        }

        var text = new System.Text.StringBuilder();
        foreach (string table in tables)
        {
            await using var rows = new NpgsqlCommand($"SELECT t::text FROM \"{table}\" t", connection);
            await using NpgsqlDataReader reader = await rows.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                text.AppendLine(reader.GetString(0));
            }
        }

        return text.ToString();
    }
}
