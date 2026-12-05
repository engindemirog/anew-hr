using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Localization;
using AnewHr.Domain.Tenancy;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.Localization;

/// <summary>
/// Spec 0006, AC-1, AC-6, AC-8, AC-10 at the repository level, each statement proven on PostgreSQL by
/// itself (lessons of spec 0004, L-a and F-1): the one-default index, the organization lock, the
/// share lock of a person's choice, moving users, and the seed for organizations made before.
/// </summary>
[Trait("Category", "Integration")]
public sealed class LanguageRepositoryTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Setup_gives_the_organization_english_as_default_and_turkish()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        using IServiceScope scope = bed.Services.CreateScope();

        IReadOnlyList<Language> languages = await scope.ServiceProvider.GetRequiredService<ILanguageRepository>().ListActiveAsync(Ct);

        languages.Select(l => (l.Tag, l.Name, l.IsDefault, l.IsBuiltIn)).ShouldBe([("en", "English", true, true), ("tr", "Türkçe", false, true)]);
    }

    [Fact]
    public async Task Second_default_is_refused_by_the_index()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        var german = Language.Add(Guid.CreateVersion7(), bed.Administrator.TenantId, "de", "Deutsch", DateTimeOffset.UtcNow);
        german.MakeDefault();

        DbUpdateException refused = await Should.ThrowAsync<DbUpdateException>(() => bed.StoreAsync(german));

        refused.InnerException.ShouldBeOfType<PostgresException>().ConstraintName.ShouldBe("ux_languages_one_default");
    }

    [Fact]
    public async Task Default_language_cannot_be_removed()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        var api = new AuthApi(bed.Factory.CreateApiClient());
        string admin = (await api.SignInFullyAsync("ada@acme.test")).AccessToken;
        await api.AddLanguageAsync(admin, "de", "Deutsch");
        await api.MakeDefaultAsync(admin, "de");

        foreach (string tag in new[] { "de", "en" })
        {
            ApiResult refused = await api.RemoveLanguageAsync(admin, tag);
            refused.Status.ShouldBe(System.Net.HttpStatusCode.Conflict, tag);
            refused.Code.ShouldBe("languages.default-or-english", tag);
        }

        List<Language> rows = await bed.ReadAsync(c => c.Languages.AsNoTracking().ToListAsync(Ct));
        rows.ShouldAllBe(l => l.RemovedAt == null);
        rows.Where(l => l.IsDefault).Select(l => l.Tag).ShouldBe(["de"]);
    }

    [Fact]
    public async Task A_removed_default_does_not_count_toward_the_one_default()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        var german = Language.Add(Guid.CreateVersion7(), bed.Administrator.TenantId, "de", "Deutsch", DateTimeOffset.UtcNow);
        german.MakeDefault();
        await bed.ReadAsync(c => c.Database.ExecuteSqlRawAsync("UPDATE languages SET removed_at = now() WHERE tag = 'en'", Ct));

        await bed.StoreAsync(german); // the index looks at defaults that are not removed only
    }

    [Fact]
    public async Task The_organization_lock_makes_a_second_transaction_wait_and_is_refused_outside_one()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Guid tenantId = bed.Administrator.TenantId;
        using IServiceScope first = bed.Services.CreateScope();
        using IServiceScope second = bed.Services.CreateScope();
        await Should.ThrowAsync<InvalidOperationException>(() => first.ServiceProvider.GetRequiredService<ILanguageRepository>().LockOrganizationAsync(tenantId, Ct));

        await using IDbContextTransaction firstTransaction = await first.ServiceProvider.GetRequiredService<AnewHrDbContext>().Database.BeginTransactionAsync(Ct);
        await first.ServiceProvider.GetRequiredService<ILanguageRepository>().LockOrganizationAsync(tenantId, Ct);
        await using IDbContextTransaction secondTransaction = await second.ServiceProvider.GetRequiredService<AnewHrDbContext>().Database.BeginTransactionAsync(Ct);
        Task waiting = second.ServiceProvider.GetRequiredService<ILanguageRepository>().LockOrganizationAsync(tenantId, Ct);
        await Task.WhenAny(waiting, Task.Delay(TimeSpan.FromMilliseconds(500), Ct));
        waiting.IsCompleted.ShouldBeFalse("the second lock must wait while the first transaction holds it");

        await firstTransaction.CommitAsync(Ct);
        await waiting.WaitAsync(TimeSpan.FromSeconds(10), Ct);
    }

    [Fact]
    public async Task Holding_a_language_waits_for_its_removal_and_then_finds_it_gone()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        await bed.StoreAsync(Language.Add(Guid.CreateVersion7(), bed.Administrator.TenantId, "de", "Deutsch", DateTimeOffset.UtcNow));
        using IServiceScope removal = bed.Services.CreateScope();
        using IServiceScope choice = bed.Services.CreateScope();
        await Should.ThrowAsync<InvalidOperationException>(() => choice.ServiceProvider.GetRequiredService<ILanguageRepository>().HoldActiveAsync(bed.Administrator.TenantId, "de", Ct));

        AnewHrDbContext removalContext = removal.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        await using IDbContextTransaction removing = await removalContext.Database.BeginTransactionAsync(Ct);
        await removalContext.Database.ExecuteSqlRawAsync("UPDATE languages SET removed_at = now() WHERE tag = 'de'", Ct);
        await using IDbContextTransaction choosing = await choice.ServiceProvider.GetRequiredService<AnewHrDbContext>().Database.BeginTransactionAsync(Ct);
        Task<bool> held = choice.ServiceProvider.GetRequiredService<ILanguageRepository>().HoldActiveAsync(bed.Administrator.TenantId, "de", Ct);
        await Task.WhenAny(held, Task.Delay(TimeSpan.FromMilliseconds(500), Ct));
        held.IsCompleted.ShouldBeFalse("the choice must wait for the removal in progress");

        await removing.CommitAsync(Ct);
        (await held.WaitAsync(TimeSpan.FromSeconds(10), Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task Holding_a_language_makes_its_removal_wait()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        await bed.StoreAsync(Language.Add(Guid.CreateVersion7(), bed.Administrator.TenantId, "de", "Deutsch", DateTimeOffset.UtcNow));
        using IServiceScope choice = bed.Services.CreateScope();
        using IServiceScope removal = bed.Services.CreateScope();

        await using IDbContextTransaction choosing = await choice.ServiceProvider.GetRequiredService<AnewHrDbContext>().Database.BeginTransactionAsync(Ct);
        (await choice.ServiceProvider.GetRequiredService<ILanguageRepository>().HoldActiveAsync(bed.Administrator.TenantId, "de", Ct)).ShouldBeTrue();
        AnewHrDbContext removalContext = removal.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        await using IDbContextTransaction removing = await removalContext.Database.BeginTransactionAsync(Ct);
        Task<int> removed = removalContext.Database.ExecuteSqlRawAsync("UPDATE languages SET removed_at = now() WHERE tag = 'de'", Ct);
        await Task.WhenAny(removed, Task.Delay(TimeSpan.FromMilliseconds(500), Ct));
        removed.IsCompleted.ShouldBeFalse("the removal must wait for the choice that holds the language");

        await choosing.CommitAsync(Ct);
        (await removed.WaitAsync(TimeSpan.FromSeconds(10), Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task Holding_a_language_does_not_make_another_organizations_removal_wait()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        await bed.StoreAsync(Language.Add(Guid.CreateVersion7(), bed.Administrator.TenantId, "de", "Deutsch", DateTimeOffset.UtcNow));
        Tenant globex = await TestTenants.AddTenantAsync(bed.Factory, "Globex");
        await TestTenants.QueryAsync(bed.Factory, c =>
        {
            c.Languages.Add(Language.Add(Guid.CreateVersion7(), globex.Id, "de", "Deutsch", DateTimeOffset.UtcNow));
            return c.SaveChangesAsync(Ct);
        });
        using IServiceScope choice = bed.Services.CreateScope();

        await using IDbContextTransaction choosing = await choice.ServiceProvider.GetRequiredService<AnewHrDbContext>().Database.BeginTransactionAsync(Ct);
        (await choice.ServiceProvider.GetRequiredService<ILanguageRepository>().HoldActiveAsync(bed.Administrator.TenantId, "de", Ct)).ShouldBeTrue();
        Task<int> removed = TestTenants.QueryAsync(bed.Factory, c => c.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE languages SET removed_at = now() WHERE tenant_id = {globex.Id} AND tag = 'de'", Ct));
        await Task.WhenAny(removed, Task.Delay(TimeSpan.FromSeconds(5), Ct));

        removed.IsCompleted.ShouldBeTrue("Acme's choice of de must not hold Globex's de");
        (await removed).ShouldBe(1);
        await choosing.CommitAsync(Ct);
    }

    [Fact]
    public async Task Moving_users_to_the_default_touches_only_that_language_in_this_organization()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User german = bed.NewUser("de@acme.test");
        User turkish = bed.NewUser("tr@acme.test");
        german.ChooseLanguage("de");
        turkish.ChooseLanguage("tr");
        await bed.StoreAsync(Language.Add(Guid.CreateVersion7(), bed.Administrator.TenantId, "de", "Deutsch", DateTimeOffset.UtcNow), german, turkish);
        Tenant globex = await TestTenants.AddTenantAsync(bed.Factory, "Globex");
        User other = await TestTenants.AddUserAsync(bed.Factory, globex.Id, "Gus", "gus@globex.test", Role.Admin);
        await TestTenants.QueryAsync(bed.Factory, c => c.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET preferred_language = 'de' WHERE id = {other.Id}", Ct));

        int moved;
        using (IServiceScope scope = bed.Services.CreateScope())
        {
            moved = await scope.ServiceProvider.GetRequiredService<ILanguageRepository>().MoveUsersToDefaultAsync("de", Ct);
        }

        moved.ShouldBe(1);
        Dictionary<string, string?> preferred = await TestTenants.QueryAsync(bed.Factory, c =>
            c.Users.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(u => u.Email, u => u.PreferredLanguage, Ct));
        preferred["de@acme.test"].ShouldBeNull();
        preferred["tr@acme.test"].ShouldBe("tr");
        preferred["gus@globex.test"].ShouldBe("de");
    }

    [Fact]
    public async Task Another_organizations_languages_and_translations_are_not_seen()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Tenant globex = await TestTenants.AddTenantAsync(bed.Factory, "Globex");
        await TestTenants.QueryAsync(bed.Factory, async c =>
        {
            c.Languages.Add(Language.Add(Guid.CreateVersion7(), globex.Id, "fr", "Français", DateTimeOffset.UtcNow));
            c.Translations.Add(new Translation(Guid.CreateVersion7(), globex.Id, "fr", "shell.title", "ANEW RH", DateTimeOffset.UtcNow));
            return await c.SaveChangesAsync(Ct);
        });
        using IServiceScope scope = bed.Services.CreateScope();

        (await scope.ServiceProvider.GetRequiredService<ILanguageRepository>().ListActiveAsync(Ct)).Select(l => l.Tag).ShouldBe(["en", "tr"]);
        (await scope.ServiceProvider.GetRequiredService<ILanguageRepository>().FindAsync("fr", Ct)).ShouldBeNull();
        (await scope.ServiceProvider.GetRequiredService<ITranslationRepository>().TextsAsync("fr", Ct)).ShouldBeEmpty();
        (await scope.ServiceProvider.GetRequiredService<ITranslationRepository>().FindAsync("fr", "shell.title", Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task The_migration_gives_organizations_made_before_it_english_as_default_and_turkish()
    {
        // A migration runs as the owner identity, never the application's (spec 0012, ADR-0003).
        string connectionString = TestIdentities.OwnerOf(postgres.NewInstallation());
        var options = new DbContextOptionsBuilder<AnewHrDbContext>().UseNpgsql(connectionString).UseSnakeCaseNamingConvention().Options;
        await using (var context = new AnewHrDbContext(options, new NobodySignedIn()))
        {
            await context.GetService<IMigrator>().MigrateAsync("20261204143154_UserManagement", Ct);
            await context.Database.ExecuteSqlRawAsync("INSERT INTO tenants (id, name, created_at) VALUES (gen_random_uuid(), 'Acme', now()), (gen_random_uuid(), 'Globex', now())", Ct);
            await context.Database.MigrateAsync(Ct);
        }

        await using var migrated = new AnewHrDbContext(options, new NobodySignedIn());
        var rows = await migrated.Languages.IgnoreQueryFilters().AsNoTracking()
            .Select(l => new { l.TenantId, l.Tag, l.Name, l.IsDefault, l.IsBuiltIn, l.RemovedAt })
            .ToListAsync(Ct);
        rows.Count.ShouldBe(4);
        rows.GroupBy(r => r.TenantId).ShouldAllBe(g =>
            g.OrderBy(r => r.Tag).Select(r => $"{r.Tag}|{r.Name}|{r.IsDefault}|{r.IsBuiltIn}|{r.RemovedAt}").SequenceEqual(new[] { "en|English|True|True|", "tr|Türkçe|False|True|" }));
    }

    private sealed class NobodySignedIn : AnewHr.Application.Common.Security.ICurrentUser
    {
        public bool IsAuthenticated => false;

        public Guid? UserId => null;

        public Guid? TenantId => null;

        public Guid? SessionId => null;

        public Role? Role => null;
    }
}
