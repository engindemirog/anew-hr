using System.Net;
using AnewHr.Domain.Identity;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AnewHr.IntegrationTests.Localization;

/// <summary>Spec 0006, AC-7, AC-8 and plan A-1: a person's own language.</summary>
[Trait("Category", "Integration")]
public sealed class MyLanguageTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Choice_follows_the_account()
    {
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());
        await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch");
        string sam = await install.SignedInAsync("sam@acme.test", Role.Employee);
        (await install.Api.MyLanguageAsync(sam)).ShouldBe("en"); // no choice yet: the organization's default
        (await install.Api.MeAsync(sam)).Json.GetProperty("languageChosen").GetBoolean().ShouldBeFalse(); // F-7

        (await install.Api.SetMyLanguageAsync(sam, "DE")).Status.ShouldBe(HttpStatusCode.NoContent);

        var otherBrowser = new AuthApi(install.Factory.CreateApiClient());
        string again = (await otherBrowser.SignInFullyAsync("sam@acme.test")).AccessToken;
        (await otherBrowser.MyLanguageAsync(again)).ShouldBe("de");
        (await otherBrowser.MeAsync(again)).Json.GetProperty("languageChosen").GetBoolean().ShouldBeTrue();

        await install.Api.MakeDefaultAsync(install.Admin, "tr");
        (await otherBrowser.MyLanguageAsync(again)).ShouldBe("de"); // their own choice wins over the default
        (await install.Api.MyLanguageAsync(install.Admin)).ShouldBe("tr");
    }

    [Fact]
    public async Task A_language_not_offered_is_refused()
    {
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());

        foreach (string tag in new[] { "fr", "not a tag", "" })
        {
            ApiResult refused = await install.Api.SetMyLanguageAsync(install.Admin, tag);
            refused.Status.ShouldBe(HttpStatusCode.Conflict, tag);
            refused.Code.ShouldBe("languages.not-found", tag);
        }

        (await install.Api.SetMyLanguageAsync("not-a-token", "tr")).Status.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_choice_waits_for_a_removal_then_is_refused()
    {
        await using LanguageTestInstall install = await LanguageTestInstall.CreateAsync(postgres.NewInstallation());
        await install.Api.AddLanguageAsync(install.Admin, "de", "Deutsch");
        string sam = await install.SignedInAsync("sam@acme.test", Role.Employee);
        Task<ApiResult> choice;

        // The Administrator's removal holds the organization and the language row, as the API does.
        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction removal = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM tenants WHERE id = {install.TenantId} FOR UPDATE", Ct);
            await context.Database.ExecuteSqlRawAsync("UPDATE languages SET removed_at = now() WHERE tag = 'de'", Ct);

            choice = install.Api.SetMyLanguageAsync(sam, "de");
            await Task.WhenAny(choice, Task.Delay(TimeSpan.FromMilliseconds(750), Ct));
            choice.IsCompleted.ShouldBeFalse("the choice must wait for the removal in progress");

            await context.Database.ExecuteSqlRawAsync("UPDATE users SET preferred_language = NULL WHERE preferred_language = 'de'", Ct);
            await removal.CommitAsync(Ct);
        }

        ApiResult answer = await choice.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        answer.Status.ShouldBe(HttpStatusCode.Conflict);
        answer.Code.ShouldBe("languages.not-found");
        (await install.Api.MyLanguageAsync(sam)).ShouldBe("en");
        string? stored = await TestTenants.QueryAsync(install.Factory, c => c.Users.IgnoreQueryFilters().Where(u => u.Email == "sam@acme.test").Select(u => u.PreferredLanguage).SingleAsync(Ct));
        stored.ShouldBeNull();
    }
}
