using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Tenancy;
using AnewHr.IntegrationTests.Candidates;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.Integration;

/// <summary>
/// Spec 0023 on PostgreSQL, by itself: the key table holds an identifier and a hash and nothing that could hold the key
/// text (AC-1); the database checks the key's shape; both record tables refuse every rewrite (AC-2, the owner's trigger —
/// the application identity's rights are AppIdentityRightsTests'); the directory finds a key across organizations by its
/// public identifier only, while every other read stays inside the signed-in organization (A7).
/// </summary>
[Trait("Category", "Integration")]
public sealed class IntegrationKeyPersistenceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset Now = CandidatePersistenceTests.Now;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static (IntegrationKey Key, IntegrationKeyText Text) NewKey(User creator, string name = "Reporting warehouse", bool positions = true, bool applications = true, int days = 90)
    {
        IntegrationKeyText text = IntegrationKeyText.Generate();
        return (new IntegrationKey(Guid.CreateVersion7(), creator.TenantId, text.PublicId, System.Security.Cryptography.SHA256.HashData(text.Secret), name, positions, applications, creator.Id, Now, Now.AddDays(days)), text);
    }

    [Fact]
    public async Task AC1_the_key_table_holds_the_public_identifier_and_a_32_byte_hash_and_no_column_for_the_key_text()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        (IntegrationKey key, IntegrationKeyText text) = NewKey(bed.Administrator);
        await bed.StoreAsync(key);

        List<string> columns = await TestIdentities.ReadAsync(
            TestIdentities.OwnerOf(bed.ConnectionString),
            "SELECT column_name || ' ' || data_type FROM information_schema.columns WHERE table_name = 'integration_keys' ORDER BY column_name");
        columns.ShouldBe(
        [
            "created_at timestamp with time zone", "created_by_user_id uuid", "expires_at timestamp with time zone", "id uuid",
            "name character varying", "public_id character varying", "read_applications boolean", "read_positions boolean",
            "revoked_at timestamp with time zone", "revoked_by_user_id uuid", "secret_hash bytea", "tenant_id uuid",
        ]);

        // The whole row as text: the identifier is there, the secret part of the key is not, in any form.
        string row = (await TestIdentities.ReadAsync(TestIdentities.OwnerOf(bed.ConnectionString), "SELECT row_to_json(k)::text FROM integration_keys k")).Single();
        row.ShouldContain(text.PublicId);
        string revealed = text.Reveal();
        row.ShouldNotContain(revealed[18..]);
        row.ShouldNotContain(Convert.ToHexString(text.Secret).ToLowerInvariant());
        row.ShouldNotContain(Convert.ToBase64String(text.Secret));
        row.ShouldContain(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(text.Secret)).ToLowerInvariant());
    }

    [Fact]
    public async Task AC1_the_database_refuses_a_key_of_another_shape_and_a_second_key_with_the_same_identifier()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User admin = bed.Administrator;
        (IntegrationKey stored, _) = NewKey(admin);
        await bed.StoreAsync(stored);
        string Insert(string publicId, string name, bool positions, bool applications, int hashBytes = 32, string expires = "now() + interval '1 day'", string revoked = "NULL, NULL") =>
            $"INSERT INTO integration_keys (id, tenant_id, public_id, secret_hash, name, read_positions, read_applications, created_by_user_id, created_at, expires_at, revoked_at, revoked_by_user_id) "
            + $"VALUES ('{Guid.CreateVersion7()}', '{admin.TenantId}', '{publicId}', decode(repeat('ab', {hashBytes}), 'hex'), '{name}', {positions}, {applications}, '{admin.Id}', now(), {expires}, {revoked})";

        (await TestIdentities.ExecuteAsync(bed.ConnectionString, Insert("ZZZZZZZZZZZ1", "Fine", true, false))).ShouldBe(1);
        foreach ((string sql, string constraint) in new[]
        {
            (Insert("ZZZZZZZZZZZ2", "None", false, false), "ck_integration_keys_permission"),
            (Insert("ZZZZZZZZZZZ3", string.Empty, true, true), "ck_integration_keys_name"),
            (Insert("ZZZZZZZZZZ4", "Short id", true, true), "ck_integration_keys_public_id"),
            (Insert("ZZZZZZZZZZZ5", "Short hash", true, true, hashBytes: 31), "ck_integration_keys_secret_hash"),
            (Insert("ZZZZZZZZZZZ6", "Past", true, true, expires: "now() - interval '1 day'"), "ck_integration_keys_expiry"),
            (Insert("ZZZZZZZZZZZ7", "Half revoked", true, true, revoked: "now(), NULL"), "ck_integration_keys_revoked"),
            (Insert(stored.PublicId, "Same identifier", true, true), "ux_integration_keys_public_id"),
        })
        {
            PostgresException error = await Should.ThrowAsync<PostgresException>(() => TestIdentities.ExecuteAsync(bed.ConnectionString, sql));
            error.ConstraintName.ShouldBe(constraint, sql);
        }

        Should.Throw<ArgumentException>(() => new IntegrationKey(Guid.CreateVersion7(), admin.TenantId, "ZZZZZZZZZZZ8", new byte[32], "x", false, false, admin.Id, Now, Now.AddDays(1)));
        Should.Throw<ArgumentException>(() => new IntegrationKey(Guid.CreateVersion7(), admin.TenantId, "ZZZZZZZZZZZ8", new byte[32], "x", true, false, admin.Id, Now, Now));
    }

    [Fact]
    public async Task AC2_the_change_and_call_record_tables_refuse_update_delete_and_truncate()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User admin = bed.Administrator;
        (IntegrationKey key, _) = NewKey(admin);
        await bed.StoreAsync(key);
        using (IServiceScope scope = bed.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IIntegrationKeyChangeLog>().Append(new IntegrationKeyChangeRecord(Guid.CreateVersion7(), admin.TenantId, admin.Id, key.Id, IntegrationKeyChangeKind.Created, Now));
            scope.ServiceProvider.GetRequiredService<IIntegrationCallLog>().Append(new IntegrationCallRecord(Guid.CreateVersion7(), admin.TenantId, key.Id, Now, IntegrationList.Positions, null, 7));
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
        }

        foreach (string table in new[] { "integration_key_change_records", "integration_call_records" })
        {
            foreach (string sql in new[] { $"UPDATE {table} SET at = now()", $"DELETE FROM {table}", $"TRUNCATE {table}" })
            {
                // As the owner, who holds every right: what refuses is the table's own trigger (Known traps, spec 0012).
                PostgresException error = await Should.ThrowAsync<PostgresException>(() => bed.AsOwnerAsync(sql));
                error.SqlState.ShouldBe("42501", sql);
                error.MessageText.ShouldBe($"{table} is append-only", sql);
            }
        }

        (await bed.ReadAsync(c => c.IntegrationCallRecords.SingleAsync(Ct))).Items.ShouldBe(7);
        (await bed.ReadAsync(c => c.IntegrationKeyChangeRecords.SingleAsync(Ct))).Kind.ShouldBe(IntegrationKeyChangeKind.Created);
    }

    /// <summary>
    /// Fix round 1 (review I-4): a revoked key stays revoked — no identity, the owner included, can clear or change its
    /// revocation or anything else of it — and no key row is ever deleted. Revoking an active key is the one change
    /// allowed. (TRUNCATE is refused by the record tables' foreign keys and their own no-truncate triggers.)
    /// </summary>
    [Fact]
    public async Task I4_a_revoked_key_stays_revoked_and_no_key_row_is_deleted()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User admin = bed.Administrator;
        (IntegrationKey active, _) = NewKey(admin, "Active");
        (IntegrationKey revoked, _) = NewKey(admin, "Revoked");
        await bed.StoreAsync(active, revoked);
        string app = TestIdentities.AppOf(bed.ConnectionString);
        string owner = TestIdentities.OwnerOf(bed.ConnectionString);

        (await TestIdentities.ExecuteAsync(app, $"UPDATE integration_keys SET revoked_at = now(), revoked_by_user_id = '{admin.Id}' WHERE id = '{revoked.Id}' AND revoked_at IS NULL"))
            .ShouldBe(1, "revoking an active key is allowed");
        (await TestIdentities.ExecuteAsync(app, $"UPDATE integration_keys SET name = 'Active renamed' WHERE id = '{active.Id}'"))
            .ShouldBe(1, "an active key is an ordinary row");

        foreach (string identity in new[] { app, owner })
        {
            foreach (string sql in new[]
            {
                $"UPDATE integration_keys SET revoked_at = NULL, revoked_by_user_id = NULL WHERE id = '{revoked.Id}'",
                $"UPDATE integration_keys SET revoked_at = revoked_at - interval '1 day' WHERE id = '{revoked.Id}'",
                $"UPDATE integration_keys SET revoked_at = revoked_at + interval '1 day' WHERE id = '{revoked.Id}'",
                $"UPDATE integration_keys SET expires_at = expires_at + interval '1 day' WHERE id = '{revoked.Id}'",
                $"UPDATE integration_keys SET name = 'Renamed' WHERE id = '{revoked.Id}'",
            })
            {
                PostgresException error = await Should.ThrowAsync<PostgresException>(() => TestIdentities.ExecuteAsync(identity, sql));
                error.SqlState.ShouldBe("42501", sql);
                error.MessageText.ShouldBe("a revoked integration key stays revoked", sql);
            }

            foreach (Guid id in new[] { active.Id, revoked.Id })
            {
                string sql = $"DELETE FROM integration_keys WHERE id = '{id}'";
                PostgresException error = await Should.ThrowAsync<PostgresException>(() => TestIdentities.ExecuteAsync(identity, sql));
                error.SqlState.ShouldBe("42501", sql);
                error.MessageText.ShouldBe("integration_keys rows are never deleted", sql);
            }
        }

        (await Should.ThrowAsync<PostgresException>(() => TestIdentities.ExecuteAsync(owner, "TRUNCATE integration_keys"))).SqlState.ShouldBe("0A000", "referenced by the record tables");
        PostgresException cascade = await Should.ThrowAsync<PostgresException>(() => TestIdentities.ExecuteAsync(owner, "TRUNCATE integration_keys CASCADE"));
        cascade.SqlState.ShouldBe("42501");
        cascade.MessageText.ShouldEndWith("is append-only");

        (await TestIdentities.ReadAsync(owner, "SELECT name || ' ' || (revoked_at IS NOT NULL)::text FROM integration_keys ORDER BY name"))
            .ShouldBe(["Active renamed false", "Revoked true"]);
    }

    [Fact]
    public async Task AC7_the_call_record_holds_a_position_for_applications_only_and_at_most_100_items()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User admin = bed.Administrator;
        (IntegrationKey key, _) = NewKey(admin);
        await bed.StoreAsync(key);
        string Insert(string list, string position, int items) =>
            $"INSERT INTO integration_call_records (id, tenant_id, key_id, at, list, position_id, items) VALUES ('{Guid.CreateVersion7()}', '{admin.TenantId}', '{key.Id}', now(), '{list}', {position}, {items})";

        foreach ((string sql, string constraint) in new[]
        {
            (Insert("Applications", "NULL", 1), "ck_integration_call_records_position"),
            (Insert("Positions", "NULL", 101), "ck_integration_call_records_items"),
            (Insert("Positions", "NULL", -1), "ck_integration_call_records_items"),
            (Insert("Candidates", "NULL", 1), "ck_integration_call_records_list"),
        })
        {
            (await Should.ThrowAsync<PostgresException>(() => TestIdentities.ExecuteAsync(bed.ConnectionString, sql))).ConstraintName.ShouldBe(constraint, sql);
        }

        Should.Throw<ArgumentException>(() => new IntegrationCallRecord(Guid.CreateVersion7(), admin.TenantId, key.Id, Now, IntegrationList.Applications, null, 1));
        Should.Throw<ArgumentException>(() => new IntegrationCallRecord(Guid.CreateVersion7(), admin.TenantId, key.Id, Now, IntegrationList.Positions, Guid.CreateVersion7(), 1));
        Should.Throw<ArgumentOutOfRangeException>(() => new IntegrationCallRecord(Guid.CreateVersion7(), admin.TenantId, key.Id, Now, IntegrationList.Positions, null, 101));
    }

    [Fact]
    public async Task S4_the_directory_finds_any_organization_s_key_by_identifier_while_the_key_list_stays_in_the_signed_in_organization()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Tenant globex = await TestTenants.AddTenantAsync(bed.Factory, "Globex");
        User gul = await TestTenants.AddUserAsync(bed.Factory, globex.Id, "Gul Globex", "gul@globex.test", Role.Admin);
        (IntegrationKey theirs, IntegrationKeyText theirText) = NewKey(gul, "Globex warehouse", applications: false);
        (IntegrationKey ours, _) = NewKey(bed.Administrator);
        await TestIdentities.ExecuteAsync(
            bed.ConnectionString,
            $"INSERT INTO integration_keys (id, tenant_id, public_id, secret_hash, name, read_positions, read_applications, created_by_user_id, created_at, expires_at) "
            + $"VALUES ('{theirs.Id}', '{globex.Id}', '{theirs.PublicId}', decode('{Convert.ToHexString(theirs.SecretHash)}', 'hex'), 'Globex warehouse', true, false, '{gul.Id}', now(), now() + interval '90 days')");
        await bed.StoreAsync(ours);

        using IServiceScope scope = bed.Services.CreateScope();
        StoredIntegrationKey found = (await scope.ServiceProvider.GetRequiredService<IIntegrationKeyDirectory>().FindAsync(theirText.PublicId, Ct)).ShouldNotBeNull();
        (found.KeyId, found.TenantId, found.ReadPositions, found.ReadApplications, found.RevokedAt).ShouldBe((theirs.Id, globex.Id, true, false, (DateTimeOffset?)null));
        found.SecretHash.ShouldBe(theirs.SecretHash);
        (await scope.ServiceProvider.GetRequiredService<IIntegrationKeyDirectory>().FindAsync("NOSUCHKEY000", Ct)).ShouldBeNull();

        // Every other read is Acme's only (the bed signs in as Acme's Administrator).
        (await bed.ReadAsync(c => c.IntegrationKeys.Select(k => k.Id).ToListAsync(Ct))).ShouldBe([ours.Id]);
    }
}
