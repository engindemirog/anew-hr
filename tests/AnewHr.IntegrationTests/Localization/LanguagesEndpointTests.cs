using System.Net;
using AnewHr.Domain.Identity;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AnewHr.IntegrationTests.Localization;

/// <summary>Spec 0006 through the API: AC-1, AC-2, AC-6, AC-8, and the texts' cache headers.</summary>
[Trait("Category", "Integration")]
public sealed class LanguagesEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_organization_offers_english_as_default_and_turkish_to_everyone()
    {
        await using var fresh = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true);
        ApiResult beforeSetup = await new AuthApi(fresh.CreateApiClient()).LanguagesAsync();
        beforeSetup.Status.ShouldBe(HttpStatusCode.OK);
        beforeSetup.Tags().ShouldBe(["en", "tr"]);
        beforeSetup.Language("en").GetProperty("isDefault").GetBoolean().ShouldBeTrue();

        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());
        ApiResult anonymous = await install.Api.LanguagesAsync();
        ApiResult overview = await install.Api.LanguageOverviewAsync(install.Admin);

        anonymous.Tags().ShouldBe(["en", "tr"]);
        (anonymous.Language("en").GetProperty("name").GetString(), anonymous.Language("tr").GetProperty("name").GetString()).ShouldBe(("English", "Türkçe"));
        overview.Status.ShouldBe(HttpStatusCode.OK);
        overview.Tags().ShouldBe(["en", "tr"]);
        overview.Language("en").GetProperty("isDefault").GetBoolean().ShouldBeTrue();
        overview.Language("en").GetProperty("canBeRemoved").GetBoolean().ShouldBeFalse();
        overview.Language("tr").GetProperty("canBeRemoved").GetBoolean().ShouldBeTrue();
        (await install.Api.MyLanguageAsync(install.Admin)).ShouldBe("en");
    }

    [Fact]
    public async Task Non_admin_is_refused_every_language_operation()
    {
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());
        (await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch")).Status.ShouldBe(HttpStatusCode.OK);

        foreach ((string email, Role role) in new[] { ("hana@acme.test", Role.HrManager), ("sam@acme.test", Role.Employee), ("hil@acme.test", Role.HiringManager) })
        {
            string token = await install.SignedInAsync(email, role);
            ApiResult[] answers =
            [
                await install.Api.LanguageOverviewAsync(token),
                await install.Api.AddLanguageAsync(token, "fr", "Français"),
                await install.Api.MakeDefaultAsync(token, "de"),
                await install.Api.RemoveLanguageAsync(token, "de"),
                await install.Api.TranslationsAsync(token, "de"),
                await install.Api.SetTranslationAsync(token, "de", "shell.title", "ANEW Personal"),
            ];

            answers.ShouldAllBe(a => a.Status == HttpStatusCode.Forbidden && a.Code == "auth.forbidden", role.ToString());
            (await install.Api.LanguagesAsync(token)).Status.ShouldBe(HttpStatusCode.OK); // the switch still works for them
        }

        ApiResult after = await install.Api.LanguageOverviewAsync(install.Admin);
        after.Tags().ShouldBe(["en", "tr", "de"]);
        after.Language("en").GetProperty("isDefault").GetBoolean().ShouldBeTrue();
        after.Language("de").GetProperty("translated").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Add_language_validations()
    {
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());

        ApiResult added = await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch");
        added.Status.ShouldBe(HttpStatusCode.OK);
        (await install.Api.AddLanguageAsync(install.Admin, "de-at", "Deutsch (Österreich)")).Json.GetProperty("tag").GetString().ShouldBe("de-AT");

        var refusals = new (string Tag, string Name, string Field, string Code)[]
        {
            ("d", "D", "tag", "validation.language-tag"),
            ("deutsch", "Deutsch", "tag", "validation.language-tag"),
            ("de_DE", "Deutsch", "tag", "validation.language-tag"),
            ("x-private", "Private", "tag", "validation.language-tag"),
            ("ar", "العربية", "tag", "validation.language-rtl"),
            ("he", "עברית", "tag", "validation.language-rtl"),
            ("fr", "", "name", "validation.required"),
            ("fr", new string('x', 51), "name", "validation.too-long"),
        };
        foreach ((string tag, string name, string field, string code) in refusals)
        {
            ApiResult refused = await install.Api.AddLanguageAsync(install.Admin, tag, name);
            refused.Status.ShouldBe(HttpStatusCode.BadRequest, tag);
            refused.Json.GetProperty("errors").GetProperty(field)[0].GetString().ShouldBe(code, tag);
        }

        foreach (string present in new[] { "EN", "tr", "DE", "de-AT" })
        {
            ApiResult taken = await install.Api.AddLanguageAsync(install.Admin, present, "Again");
            taken.Status.ShouldBe(HttpStatusCode.Conflict, present);
            taken.Code.ShouldBe("languages.tag-taken", present);
        }

        (await install.Api.AddLanguageAsync(install.Admin, "fr", new string('x', 50))).Status.ShouldBe(HttpStatusCode.OK);
        ApiResult offered = await install.Api.LanguagesAsync(); // Setup and Sign in offer it too (AC-2)
        offered.Tags().ShouldBe(["en", "tr", "de", "de-AT", "fr"]);
        (await install.Api.LanguageOverviewAsync(install.Admin)).Language("de").GetProperty("translated").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Any_language_can_be_made_default_and_english_and_the_default_cannot_be_removed()
    {
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());
        await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch");

        (await install.Api.MakeDefaultAsync(install.Admin, "tr")).Status.ShouldBe(HttpStatusCode.NoContent);
        ApiResult overview = await install.Api.LanguageOverviewAsync(install.Admin);
        overview.Language("tr").GetProperty("isDefault").GetBoolean().ShouldBeTrue();
        overview.Language("en").GetProperty("isDefault").GetBoolean().ShouldBeFalse();
        overview.Language("en").GetProperty("canBeRemoved").GetBoolean().ShouldBeFalse();
        overview.Language("tr").GetProperty("canBeRemoved").GetBoolean().ShouldBeFalse();
        (await install.Api.MyLanguageAsync(install.Admin)).ShouldBe("tr");

        foreach (string tag in new[] { "en", "tr" })
        {
            ApiResult refused = await install.Api.RemoveLanguageAsync(install.Admin, tag);
            refused.Status.ShouldBe(HttpStatusCode.Conflict, tag);
            refused.Code.ShouldBe("languages.default-or-english", tag);
        }

        (await install.Api.MakeDefaultAsync(install.Admin, "de")).Status.ShouldBe(HttpStatusCode.NoContent);
        (await install.Api.RemoveLanguageAsync(install.Admin, "tr")).Status.ShouldBe(HttpStatusCode.NoContent);
        (await install.Api.LanguagesAsync()).Tags().ShouldBe(["en", "de"]);
        (await install.Api.MakeDefaultAsync(install.Admin, "tr")).Status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Removing_moves_its_users_to_the_default()
    {
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());
        await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch");
        string gerd = await install.SignedInAsync("gerd@acme.test", Role.Employee);
        (await install.Api.SetMyLanguageAsync(gerd, "de")).Status.ShouldBe(HttpStatusCode.NoContent);
        (await install.Api.MyLanguageAsync(gerd)).ShouldBe("de");

        (await install.Api.RemoveLanguageAsync(install.Admin, "de")).Status.ShouldBe(HttpStatusCode.NoContent);

        (await install.Api.LanguagesAsync(gerd)).Tags().ShouldBe(["en", "tr"]); // gone from every switch
        (await install.Api.MyLanguageAsync(gerd)).ShouldBe("en"); // the next screen, same session
        string? stored = await TestTenants.QueryAsync(install.Factory, c => c.Users.IgnoreQueryFilters().Where(u => u.Email == "gerd@acme.test").Select(u => u.PreferredLanguage).SingleAsync(Ct));
        stored.ShouldBeNull();

        (await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch")).Status.ShouldBe(HttpStatusCode.OK);
        (await install.Api.MyLanguageAsync(gerd)).ShouldBe("en"); // moved, not parked: adding it again does not move people back
    }

    [Fact]
    public async Task Re_adding_restores_translations()
    {
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());
        await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch");
        await install.Api.SetTranslationAsync(install.Admin, "de", "shell.title", "ANEW Personal");
        await install.Api.SetTranslationAsync(install.Admin, "de", "status.version", "Fassung {{version}}");

        await install.Api.RemoveLanguageAsync(install.Admin, "de");
        (await TextsResult.GetAsync(install.Factory.CreateApiClient(), "de")).Status.ShouldBe(HttpStatusCode.NotFound);
        (await install.Api.TranslationsAsync(install.Admin, "de")).Status.ShouldBe(HttpStatusCode.NotFound);

        (await install.Api.AddLanguageAsync(install.Admin, "DE", "Deutsch")).Status.ShouldBe(HttpStatusCode.OK);

        ApiResult translations = await install.Api.TranslationsAsync(install.Admin, "de");
        translations.Json.GetProperty("translated").GetInt32().ShouldBe(2);
        TextsResult texts = await TextsResult.GetAsync(install.Factory.CreateApiClient(), "de");
        texts.Json.GetProperty("shell.title").GetString().ShouldBe("ANEW Personal");
        texts.Json.GetProperty("status.version").GetString().ShouldBe("Fassung {{version}}");
    }

    [Fact]
    public async Task Texts_carry_an_etag_answer_304_while_unchanged_and_are_never_served_stale()
    {
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());
        await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch");
        HttpClient browser = install.Factory.CreateApiClient();

        TextsResult first = await TextsResult.GetAsync(browser, "de");
        first.Status.ShouldBe(HttpStatusCode.OK);
        first.CacheControl.ShouldBe("no-cache");
        first.ETag.ShouldNotBeNull();
        first.Json.EnumerateObject().ShouldBeEmpty();

        (await TextsResult.GetAsync(browser, "de", ifNoneMatch: first.ETag)).Status.ShouldBe(HttpStatusCode.NotModified);

        await install.Api.SetTranslationAsync(install.Admin, "de", "shell.title", "ANEW Personal");
        TextsResult changed = await TextsResult.GetAsync(browser, "de", ifNoneMatch: first.ETag);
        changed.Status.ShouldBe(HttpStatusCode.OK);
        changed.ETag.ShouldNotBe(first.ETag);
        changed.Json.GetProperty("shell.title").GetString().ShouldBe("ANEW Personal");

        foreach (string tag in new[] { "en", "tr", "fr", "not a tag" })
        {
            (await TextsResult.GetAsync(browser, Uri.EscapeDataString(tag))).Status.ShouldBe(HttpStatusCode.NotFound, tag);
        }
    }
}
