using System.Net;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Localization;

/// <summary>Spec 0006 through the API: AC-3 and AC-4.</summary>
[Trait("Category", "Integration")]
public sealed class TranslationsEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static async Task<int> TranslatedAsync(LanguageTestInstall install) =>
        (await install.Api.TranslationsAsync(install.Admin, "de")).Json.GetProperty("translated").GetInt32();

    [Fact]
    public async Task Catalogue_lists_every_key_with_progress()
    {
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());
        await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch");

        ApiResult screen = await install.Api.TranslationsAsync(install.Admin, "de");
        screen.Status.ShouldBe(HttpStatusCode.OK);
        int total = screen.Json.GetProperty("total").GetInt32();
        var entries = screen.Json.GetProperty("entries").EnumerateArray().ToList();
        entries.Count.ShouldBe(total);
        total.ShouldBeGreaterThan(100); // every product text of the web app's English file
        entries[0].GetProperty("key").GetString().ShouldBe("shell.title");
        entries[0].GetProperty("english").GetString().ShouldBe("ANEW HR");
        entries.ShouldAllBe(e => e.GetProperty("text").ValueKind == System.Text.Json.JsonValueKind.Null);
        (screen.Json.GetProperty("name").GetString(), screen.Json.GetProperty("translated").GetInt32()).ShouldBe(("Deutsch", 0));

        (await install.Api.SetTranslationAsync(install.Admin, "de", "shell.title", "ANEW Personal")).Status.ShouldBe(HttpStatusCode.NoContent);
        (await install.Api.SetTranslationAsync(install.Admin, "de", "shell.tagline", "Jede Entscheidung hat Belege.")).Status.ShouldBe(HttpStatusCode.NoContent);
        (await TranslatedAsync(install)).ShouldBe(2);
        (await install.Api.LanguageOverviewAsync(install.Admin)).Language("de").GetProperty("translated").GetInt32().ShouldBe(2);

        (await install.Api.SetTranslationAsync(install.Admin, "de", "shell.tagline", "")).Status.ShouldBe(HttpStatusCode.NoContent);
        (await TranslatedAsync(install)).ShouldBe(1);
        (await install.Api.TranslationsAsync(install.Admin, "de")).Json.GetProperty("entries")[0].GetProperty("text").GetString().ShouldBe("ANEW Personal");

        (await install.Api.TranslationsAsync(install.Admin, "en")).Status.ShouldBe(HttpStatusCode.NotFound); // built in: not edited here (B-29)
    }

    [Fact]
    public async Task Placeholder_mismatch_is_refused()
    {
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());
        await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch");

        foreach (string text in new[] { "Fassung", "Fassung {{versio}}", "Fassung {{version}} {{version}}" })
        {
            ApiResult refused = await install.Api.SetTranslationAsync(install.Admin, "de", "status.version", text);
            refused.Status.ShouldBe(HttpStatusCode.BadRequest, text);
            refused.Json.GetProperty("errors").GetProperty("text")[0].GetString().ShouldBe("validation.placeholders", text);
        }

        (await install.Api.SetTranslationAsync(install.Admin, "de", "status.version", "{{version}} Fassung")).Status.ShouldBe(HttpStatusCode.NoContent);
        (await TranslatedAsync(install)).ShouldBe(1);
    }

    [Fact]
    public async Task A_thousand_characters_are_saved_a_thousand_and_one_are_refused_and_markup_stays_text()
    {
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());
        await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch");

        (await install.Api.SetTranslationAsync(install.Admin, "de", "shell.tagline", new string('x', 1000))).Status.ShouldBe(HttpStatusCode.NoContent);
        ApiResult tooLong = await install.Api.SetTranslationAsync(install.Admin, "de", "shell.tagline", new string('x', 1001));
        tooLong.Status.ShouldBe(HttpStatusCode.BadRequest);
        tooLong.Json.GetProperty("errors").GetProperty("text")[0].GetString().ShouldBe("validation.too-long");

        const string Markup = "<b>ANEW</b><script>alert(1)</script>";
        (await install.Api.SetTranslationAsync(install.Admin, "de", "shell.title", Markup)).Status.ShouldBe(HttpStatusCode.NoContent);
        (await TextsResult.GetAsync(install.Factory.CreateApiClient(), "de")).Json.GetProperty("shell.title").GetString().ShouldBe(Markup);

        (await install.Api.SetTranslationAsync(install.Admin, "de", "no.such.key", "x")).Status.ShouldBe(HttpStatusCode.NotFound);
    }
}
