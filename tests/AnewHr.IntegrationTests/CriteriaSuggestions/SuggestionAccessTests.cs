using System.Net;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.CriteriaSuggestions;

/// <summary>
/// Spec 0014, AC-8 on PostgreSQL: only HR asks for, reads and decides suggestions; a Hiring Manager (also of the
/// position), an Administrator and an Employee are refused before anything is read or called; another organization's
/// position or suggestion is not found; each organization's request uses its own engine set-up only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SuggestionAccessTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Theory]
    [InlineData("hilal@acme.test")]
    [InlineData("ada@acme.test")]
    [InlineData("emre@acme.test")]
    public async Task S0014_AC8_other_roles_are_refused_asking_reading_and_deciding_and_nothing_is_called_or_recorded(string email)
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena, hiringManagerId: install.Hilal.Id);
        Guid suggestion = (await install.SuggestedAsync(sena, id, SuggestionInstall.Typical))[0];
        uint version = await install.Positions.VersionAsync(sena, id);
        int calls = install.Provider.Calls;
        string other = await install.TokenAsync(email);
        install.Provider.Script.Enqueue(SuggestionInstall.Typical);

        ApiResult[] answers =
        [
            await install.GetAsync(other, id),
            await install.SuggestAsync(other, id),
            await install.AcceptAsync(other, id, suggestion, version),
            await install.AcceptAsync(other, id, suggestion, version, "Text", "Required", "Note"),
            await install.DismissAsync(other, id, suggestion),
        ];

        answers.ShouldAllBe(a => a.Status == HttpStatusCode.Forbidden && a.Code == "auth.forbidden");
        install.Provider.Calls.ShouldBe(calls);
        (await install.RunsAsync()).Count.ShouldBe(1);
        (await install.DecisionsAsync()).ShouldBeEmpty();
        (await install.EngineCallsAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task S0014_AC8_signed_out_requests_are_refused()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);

        (await install.GetAsync(null, id)).Status.ShouldBe(HttpStatusCode.Unauthorized);
        (await install.SuggestAsync(null, id)).Status.ShouldBe(HttpStatusCode.Unauthorized);
        install.Provider.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task S0014_AC8_another_organization_s_position_and_suggestion_are_not_found_and_its_engine_is_never_used()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);
        Guid suggestion = (await install.SuggestedAsync(sena, id, SuggestionInstall.Typical))[0];
        string gizem = await install.TokenAsync("gizem@globex.test");
        Guid globexDraft = await install.DraftAsync(gizem);
        int calls = install.Provider.Calls;

        ApiResult[] answers =
        [
            await install.GetAsync(gizem, id),
            await install.SuggestAsync(gizem, id),
            await install.AcceptAsync(gizem, id, suggestion, 1),
            await install.DismissAsync(gizem, id, suggestion),
            await install.AcceptAsync(gizem, globexDraft, suggestion, await install.Positions.VersionAsync(gizem, globexDraft)),
            await install.DismissAsync(gizem, globexDraft, suggestion),
        ];

        answers.ShouldAllBe(a => a.Status == HttpStatusCode.NotFound && a.Code == "not-found");
        install.Provider.Calls.ShouldBe(calls);
        (await install.DecisionsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task S0014_AC8_with_Acme_set_up_and_Globex_not_Globex_gets_not_configured_and_Acme_s_key_is_never_used_for_it()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string gizem = await install.TokenAsync("gizem@globex.test");
        Guid globexDraft = await install.DraftAsync(gizem);

        ApiResult unavailable = await install.SuggestAsync(gizem, globexDraft);

        (unavailable.Status, unavailable.Code).ShouldBe((HttpStatusCode.ServiceUnavailable, "engine-unavailable"));
        unavailable.Json.GetProperty("reason").GetString().ShouldBe("NotConfigured");
        install.Provider.Calls.ShouldBe(0);
        install.Provider.KeysSeen.ShouldNotContain(EngineInstall.KeyA[^4..]);
    }

    [Fact]
    public async Task S0014_AC8_each_organization_s_request_uses_its_own_key()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        await install.ConfigureAsync(await install.TokenAsync("gul@globex.test"), EngineInstall.GlobexKey);
        string gizem = await install.TokenAsync("gizem@globex.test");
        string sena = await install.TokenAsync("sena@acme.test");
        while (install.Provider.KeysSeen.TryDequeue(out _))
        {
        }

        await install.SuggestedAsync(gizem, await install.DraftAsync(gizem), SuggestionInstall.Typical);
        await install.SuggestedAsync(sena, await install.DraftAsync(sena), SuggestionInstall.Typical);

        install.Provider.KeysSeen.ShouldBe([EngineInstall.GlobexKey[^4..], EngineInstall.KeyA[^4..]]);
    }
}
