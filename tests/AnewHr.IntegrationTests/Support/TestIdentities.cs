using System.Security.Cryptography;
using Npgsql;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// The test run's database identities (spec 0012, ADR-0003): the container's administrator, the owner identity
/// that migrates, and the application identity every test's product connects as. Passwords are random per
/// test run, so no credential is committed; any connection string of the run is turned into another identity's
/// by swapping its user and password.
/// </summary>
public static class TestIdentities
{
    public const string Admin = "postgres";
    public const string Owner = "anewhr_owner";
    public const string App = "anewhr_app";

    public static string AdminPassword { get; } = NewPassword();

    public static string OwnerPassword { get; } = NewPassword();

    public static string AppPassword { get; } = NewPassword();

    /// <summary>Hex only, so it can stand inside a SQL string literal as it is.</summary>
    public static string NewPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    public static string AdminOf(string connectionString) => As(connectionString, Admin, AdminPassword);

    public static string OwnerOf(string connectionString) => As(connectionString, Owner, OwnerPassword);

    public static string AppOf(string connectionString) => As(connectionString, App, AppPassword);

    public static string As(string connectionString, string user, string password) =>
        new NpgsqlConnectionStringBuilder(connectionString) { Username = user, Password = password }.ConnectionString;

    /// <summary>Runs statements on a connection of its own and returns the affected rows.</summary>
    public static async Task<int> ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Reads the first column of every row as text.</summary>
    public static async Task<List<string>> ReadAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        List<string> rows = [];
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            rows.Add(reader.IsDBNull(0) ? "" : reader.GetValue(0).ToString()!);
        }

        return rows;
    }
}
