using System.Net;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Localization;
using AnewHr.Domain.Tenancy;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Localization;

/// <summary>Spec 0006, AC-10 (S4): another organization's languages and translations are neither listed nor changed; addressing them answers 404.</summary>
[Trait("Category", "Integration")]
public sealed class LanguageTenantIsolationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Another_organizations_language_is_not_listed_and_answers_not_found()
    {
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());
        Tenant globex = await TestTenants.AddTenantAsync(install.Factory, "Globex");
        await TestTenants.QueryAsync(install.Factory, async c =>
        {
            c.Languages.AddRange(Language.BuiltIns(globex.Id, DateTimeOffset.UtcNow));
            c.Languages.Add(Language.Add(Guid.CreateVersion7(), globex.Id, "fr", "Français", DateTimeOffset.UtcNow));
            c.Translations.Add(new Translation(Guid.CreateVersion7(), globex.Id, "fr", "shell.title", "ANEW RH", DateTimeOffset.UtcNow));
            return await c.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        await TestTenants.AddUserAsync(install.Factory, globex.Id, "Gus Globex", "gus@globex.test", Role.Admin);
        string gus = (await install.Api.SignInFullyAsync("gus@globex.test")).AccessToken;

        (await install.Api.LanguageOverviewAsync(install.Admin)).Tags().ShouldBe(["en", "tr"]);
        (await install.Api.LanguagesAsync(install.Admin)).Tags().ShouldBe(["en", "tr"]);
        (await install.Api.LanguagesAsync()).Tags().ShouldBe(["en", "tr"]); // before sign-in: the installation's organization
        ApiResult[] fromAcme =
        [
            await install.Api.TranslationsAsync(install.Admin, "fr"),
            await install.Api.SetTranslationAsync(install.Admin, "fr", "shell.title", "Hijacked"),
            await install.Api.MakeDefaultAsync(install.Admin, "fr"),
            await install.Api.RemoveLanguageAsync(install.Admin, "fr"),
        ];
        fromAcme.ShouldAllBe(a => a.Status == HttpStatusCode.NotFound && a.Code == "not-found");
        (await TextsResult.GetAsync(install.Factory.CreateApiClient(), "fr", install.Admin)).Status.ShouldBe(HttpStatusCode.NotFound);
        (await TextsResult.GetAsync(install.Factory.CreateApiClient(), "fr")).Status.ShouldBe(HttpStatusCode.NotFound);
        (await install.Api.SetMyLanguageAsync(install.Admin, "fr")).Code.ShouldBe("languages.not-found");

        // Globex still has its own, untouched; and Acme's Deutsch is not Globex's.
        await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch");
        ApiResult globexOverview = await install.Api.LanguageOverviewAsync(gus);
        globexOverview.Tags().ShouldBe(["en", "tr", "fr"]);
        globexOverview.Language("fr").GetProperty("isDefault").GetBoolean().ShouldBeFalse();
        (await install.Api.TranslationsAsync(gus, "fr")).Json.GetProperty("entries")[0].GetProperty("text").GetString().ShouldBe("ANEW RH");
        (await TextsResult.GetAsync(install.Factory.CreateApiClient(), "fr", gus)).Json.GetProperty("shell.title").GetString().ShouldBe("ANEW RH");
        (await install.Api.TranslationsAsync(gus, "de")).Status.ShouldBe(HttpStatusCode.NotFound);
        (await install.Api.RemoveLanguageAsync(gus, "de")).Status.ShouldBe(HttpStatusCode.NotFound);
    }
    [Fact]
    public async Task Each_organization_reads_only_its_own_texts_of_the_same_language()
    {
        // VERIFY round 1, F-4: both organizations have Deutsch, with different texts.
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());
        await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch");
        (await install.Api.SetTranslationAsync(install.Admin, "de", "shell.title", "ANEW Personal Acme")).Status.ShouldBe(HttpStatusCode.NoContent);
        Tenant globex = await TestTenants.AddTenantAsync(install.Factory, "Globex");
        await TestTenants.QueryAsync(install.Factory, async c =>
        {
            c.Languages.AddRange(Language.BuiltIns(globex.Id, DateTimeOffset.UtcNow));
            c.Languages.Add(Language.Add(Guid.CreateVersion7(), globex.Id, "de", "Deutsch", DateTimeOffset.UtcNow));
            c.Translations.Add(new Translation(Guid.CreateVersion7(), globex.Id, "de", "shell.title", "ANEW Personal Globex", DateTimeOffset.UtcNow));
            c.Translations.Add(new Translation(Guid.CreateVersion7(), globex.Id, "de", "shell.tagline", "Nur bei Globex", DateTimeOffset.UtcNow));
            return await c.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        await TestTenants.AddUserAsync(install.Factory, globex.Id, "Gus Globex", "gus@globex.test", Role.Admin);
        string gus = (await install.Api.SignInFullyAsync("gus@globex.test")).AccessToken;

        TextsResult anonymous = await TextsResult.GetAsync(install.Factory.CreateApiClient(), "de"); // the installation's organization
        TextsResult acme = await TextsResult.GetAsync(install.Factory.CreateApiClient(), "de", install.Admin);
        TextsResult fromGlobex = await TextsResult.GetAsync(install.Factory.CreateApiClient(), "de", gus);

        foreach (TextsResult own in new[] { anonymous, acme })
        {
            own.Status.ShouldBe(HttpStatusCode.OK);
            own.Json.EnumerateObject().Select(p => (p.Name, p.Value.GetString())).ShouldBe([("shell.title", "ANEW Personal Acme")]);
        }

        fromGlobex.Status.ShouldBe(HttpStatusCode.OK);
        fromGlobex.Json.EnumerateObject().Select(p => (p.Name, p.Value.GetString())).OrderBy(p => p.Name)
            .ShouldBe([("shell.tagline", "Nur bei Globex"), ("shell.title", "ANEW Personal Globex")]);
    }
}
