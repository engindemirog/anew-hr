using System.Net;
using System.Text.Json;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Microsoft.Extensions.AI;
using Shouldly;

namespace AnewHr.IntegrationTests.CriteriaSuggestions;

/// <summary>
/// Spec 0014, AC-1 to AC-7 through the API on PostgreSQL, with the fake provider (no network): HR asks for suggestions
/// on a draft, the engine reads the posting text only, every suggestion rests on a passage of the posting, and each is
/// accepted (as suggested or edited) or dismissed once, from the newest answer only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SuggestionEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Theory]
    [InlineData("sena@acme.test")]
    [InlineData("mert@acme.test")]
    public async Task S0014_AC1_HR_gets_suggestions_in_the_engine_s_order_with_model_and_time_and_no_criterion_is_added(string email)
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string hr = await install.TokenAsync(email);
        Guid id = await install.DraftAsync(hr);
        uint version = await install.Positions.VersionAsync(hr, id);
        install.Provider.Script.Enqueue(SuggestionInstall.Typical);

        ApiResult asked = await install.SuggestAsync(hr, id);

        asked.Status.ShouldBe(HttpStatusCode.OK, asked.Body);
        JsonElement latest = asked.Json.GetProperty("latest");
        (latest.GetProperty("model").GetString(), latest.GetProperty("requestedAt").GetDateTimeOffset(), latest.GetProperty("setAsideCount").GetInt32())
            .ShouldBe(("claude-opus-5-5", install.Clock.GetUtcNow(), 0));
        SuggestionInstall.Pending(asked).Select(s => (s.GetProperty("text").GetString(), s.GetProperty("type").GetString(), s.GetProperty("passage").GetString())).ShouldBe(
        [
            ("5+ years of backend development in C# and .NET", "Required", "At least five years of professional backend development in C# and .NET."),
            ("Fluent English", "Required", "Fluent written and spoken English."),
            ("React experience", "Preferred", "Experience with React is a plus."),
        ]);
        (await install.Positions.CriterionTextsAsync(hr, id)).ShouldBeEmpty();
        (await install.Positions.VersionAsync(hr, id)).ShouldBe(version);
        SuggestionInstall.PendingTexts(await install.GetAsync(hr, id)).Length.ShouldBe(3);
    }

    [Fact]
    public async Task S0014_AC1_a_position_nobody_asked_for_has_no_list()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);

        ApiResult view = await install.GetAsync(sena, id);

        view.Status.ShouldBe(HttpStatusCode.OK, view.Body);
        view.Json.GetProperty("latest").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Theory]
    [InlineData("open", "positions.not-draft")]
    [InlineData("closed", "positions.not-draft")]
    [InlineData("blank", "criteria-suggestions.posting-empty")]
    [InlineData("thirty", "criteria.limit")]
    public async Task S0014_AC1_a_refused_request_names_its_reason_never_reaches_the_engine_and_stores_nothing(string state, string code)
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = state switch
        {
            "open" => await install.Positions.InStatusAsync(sena, PositionStatus.Open),
            "closed" => await install.Positions.InStatusAsync(sena, PositionStatus.Closed),
            "blank" => await install.DraftAsync(sena, posting: "   "),
            _ => await install.DraftAsync(sena),
        };
        if (state == "thirty")
        {
            await install.Positions.WithCriteriaAsync(sena, id, [.. Enumerable.Range(1, 30).Select(i => $"Criterion {i}")]);
        }

        ApiResult refused = await install.SuggestAsync(sena, id);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, code));
        install.Provider.Calls.ShouldBe(0);
        (await install.RunsAsync()).ShouldBeEmpty();
        (await install.EngineCallsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task S0014_AC2_the_provider_receives_the_task_s_instructions_and_the_posting_text_as_its_only_data()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid hilal = install.Hilal.Id;
        Guid id = await install.DraftAsync(sena, hiringManagerId: hilal);
        await install.Positions.WithCriteriaAsync(sena, id, "An existing criterion");

        await install.SuggestedAsync(sena, id, SuggestionInstall.Typical);

        IReadOnlyList<ChatMessage> messages = install.Provider.MessagesSeen.Single();
        messages.Select(m => m.Role).ShouldBe([ChatRole.System, ChatRole.User]);
        string user = messages[1].Text;
        string data = user[(user.IndexOf("<data>\n", StringComparison.Ordinal) + 7)..user.LastIndexOf("\n</data>", StringComparison.Ordinal)];
        using JsonDocument sent = JsonDocument.Parse(data);
        sent.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(["postingText"]);
        sent.RootElement.GetProperty("postingText").GetString().ShouldBe(SuggestionInstall.Posting);
        foreach (string absent in new[] { "Backend Developer\",", "Hilal", "hilal@acme.test", "An existing criterion", "Sena", id.ToString(), hilal.ToString(), "Acme" })
        {
            string.Concat(messages.Select(m => m.Text)).Replace(SuggestionInstall.Posting, string.Empty).ShouldNotContain(absent);
        }
    }

    [Fact]
    public async Task S0014_AC3_a_suggestion_whose_passage_is_not_in_the_posting_is_set_aside_and_counted_and_the_rest_kept_as_written()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);
        install.Provider.Script.Enqueue(SuggestionInstall.Answer(
            ("Fluent English", "required", "Interview.", "Fluent written and spoken English."),
            ("Kubernetes", "preferred", "Interview.", "Experience with Kubernetes."),
            ("FLUENT ENGLISH", "required", "CV.", "Fluent written and spoken English.")));

        ApiResult asked = await install.SuggestAsync(sena, id);

        asked.Status.ShouldBe(HttpStatusCode.OK, asked.Body);
        SuggestionInstall.PendingTexts(asked).ShouldBe(["Fluent English"]);
        asked.Json.GetProperty("latest").GetProperty("setAsideCount").GetInt32().ShouldBe(2);
        CriteriaSuggestionRun stored = (await install.RunsAsync()).Single();
        (stored.SetAsideCount, stored.Suggestions.Single().PostingPassage).ShouldBe((2, "Fluent written and spoken English."));
    }

    /// <summary>
    /// VERIFY round 1, Info-2 and review round 1, L-4, end to end on PostgreSQL: a passage in another letter case is set
    /// aside; a posting stored in decomposed form (NFD) matches a passage written composed, and the passage is stored as
    /// the engine sent it.
    /// </summary>
    [Fact]
    public async Task S0014_AC3_a_passage_in_other_letter_case_is_set_aside_and_a_decomposed_posting_matches_a_composed_passage()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string posting = "Kıdemli Muhasebe Uzmanı\n\nİyi derecede İngilizce şart. Dış ticaret işlemlerinde deneyim artı.".Normalize(System.Text.NormalizationForm.FormD);
        Guid id = await install.DraftAsync(sena, posting);
        install.Provider.Script.Enqueue(SuggestionInstall.Answer(
            ("İyi derecede İngilizce", "required", "Mülakat.", "İyi derecede İngilizce şart."),
            ("Dış ticaret deneyimi", "preferred", "CV.", "dış ticaret işlemlerinde deneyim artı.")));

        ApiResult asked = await install.SuggestAsync(sena, id);

        asked.Status.ShouldBe(HttpStatusCode.OK, asked.Body);
        SuggestionInstall.PendingTexts(asked).ShouldBe(["İyi derecede İngilizce"]);
        asked.Json.GetProperty("latest").GetProperty("setAsideCount").GetInt32().ShouldBe(1, "case counts");
        CriteriaSuggestionRun stored = (await install.RunsAsync()).Single();
        stored.Suggestions.Single().PostingPassage.ShouldBe("İyi derecede İngilizce şart.", "stored as the engine sent it (composed), not as the posting is written");
    }

    [Fact]
    public async Task S0014_AC3_an_answer_with_no_suggestions_is_a_stored_list_of_none()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);

        Guid[] pending = await install.SuggestedAsync(sena, id, "{\"suggestions\":[]}");

        pending.ShouldBeEmpty();
        (await install.RunsAsync()).Single().Suggestions.ShouldBeEmpty();
    }

    [Fact]
    public async Task S0014_AC3_text_and_note_keep_their_characters_exactly_as_the_engine_wrote_them()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        const string posting = "Muhasebe Uzmanı\n\nİyi derecede İngilizce <şart> & \"önemli\".";
        Guid id = await install.DraftAsync(sena, posting);

        ApiResult view = await install.GetAsync(sena, id);
        install.Provider.Script.Enqueue(SuggestionInstall.Answer(("İngilizce <iyi> & \"akıcı\"", "required", "Mülakat: İngilizce bölüm.", "İyi derecede İngilizce <şart> & \"önemli\".")));
        ApiResult asked = await install.SuggestAsync(sena, id);

        view.Status.ShouldBe(HttpStatusCode.OK);
        JsonElement suggestion = SuggestionInstall.Pending(asked).Single();
        suggestion.GetProperty("text").GetString().ShouldBe("İngilizce <iyi> & \"akıcı\"");
        suggestion.GetProperty("passage").GetString().ShouldBe("İyi derecede İngilizce <şart> & \"önemli\".");
        suggestion.GetProperty("note").GetString().ShouldBe("Mülakat: İngilizce bölüm.");
    }

    [Fact]
    public async Task S0014_AC4_accepting_as_suggested_adds_the_criterion_last_marked_as_from_a_suggestion_with_the_0009_record_and_one_decision()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena, hiringManagerId: install.Hilal.Id);
        await install.Positions.WithCriteriaAsync(sena, id, "Existing");
        Guid[] pending = await install.SuggestedAsync(sena, id, SuggestionInstall.Typical);

        ApiResult accepted = await install.AcceptAsync(sena, id, pending[1], await install.Positions.VersionAsync(sena, id));

        accepted.Status.ShouldBe(HttpStatusCode.OK, accepted.Body);
        JsonElement[] criteria = [.. accepted.Json.GetProperty("position").GetProperty("criteria").EnumerateArray()];
        criteria.Select(c => (c.GetProperty("text").GetString(), c.GetProperty("type").GetString(), c.GetProperty("fromSuggestion").GetBoolean()))
            .ShouldBe([("Existing", "Required", false), ("Fluent English", "Required", true)]);
        JsonElement latest = accepted.Json.GetProperty("suggestions").GetProperty("latest");
        latest.GetProperty("accepted").GetInt32().ShouldBe(1);
        latest.GetProperty("pending").EnumerateArray().Select(s => s.GetProperty("id").GetGuid()).ToArray().ShouldBe([pending[0], pending[2]]);
        (await install.StoredCriteriaAsync(id))[1].SuggestionId.ShouldBe(pending[1]);
        (await install.CriterionRecordsAsync(id)).Count(r => r.Kind == CriterionChangeKind.Added).ShouldBe(2);
        SuggestionDecision decision = (await install.DecisionsAsync()).Single();
        (decision.SuggestionId, decision.Kind, decision.ActorUserId).ShouldBe((pending[1], SuggestionDecisionKind.Accepted, install.Specialist.Id));

        // The marker shows to everyone who sees the criteria (spec 0014, Requirement 6): the Hiring Manager too.
        string hilal = await install.TokenAsync("hilal@acme.test");
        (await install.Positions.GetAsync(hilal, id)).Json.GetProperty("criteria").EnumerateArray().Select(c => c.GetProperty("fromSuggestion").GetBoolean()).ToArray().ShouldBe([false, true]);
    }

    [Fact]
    public async Task S0014_AC4_edit_and_accept_keeps_the_person_s_words_and_the_suggestion_keeps_the_engine_s()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);
        Guid[] pending = await install.SuggestedAsync(sena, id, SuggestionInstall.Typical);

        ApiResult accepted = await install.AcceptAsync(sena, id, pending[2], await install.Positions.VersionAsync(sena, id), " React or Vue ", "Required", "Portfolio");

        accepted.Status.ShouldBe(HttpStatusCode.OK, accepted.Body);
        Criterion stored = (await install.StoredCriteriaAsync(id)).Single();
        (stored.Text, stored.Type, stored.VerifiabilityNote).ShouldBe(("React or Vue", CriterionType.Required, "Portfolio"));
        (await install.DecisionsAsync()).Single().Kind.ShouldBe(SuggestionDecisionKind.AcceptedWithChanges);
        (await install.RunsAsync()).Single().Suggestions[2].Text.ShouldBe("React experience");
    }

    [Theory]
    [InlineData("", "Required", "Note", "text", "validation.required")]
    [InlineData("Text", "required", "Note", "type", "criteria.type-invalid")]
    [InlineData("Line one\nline two", "Required", "Note", "text", "validation.single-line")]
    public async Task S0014_AC4_an_edit_follows_0009_s_field_rules_and_a_refusal_writes_nothing(string text, string type, string note, string field, string message)
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);
        Guid[] pending = await install.SuggestedAsync(sena, id, SuggestionInstall.Typical);

        ApiResult refused = await install.AcceptAsync(sena, id, pending[0], await install.Positions.VersionAsync(sena, id), text, type, note);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.BadRequest, "validation"));
        refused.Json.GetProperty("errors").GetProperty(field).EnumerateArray().Select(e => e.GetString()).ToArray().ShouldContain(message);
        (await install.DecisionsAsync()).ShouldBeEmpty();
        (await install.StoredCriteriaAsync(id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task S0014_AC4_accepting_a_duplicate_of_a_criterion_is_refused_and_the_suggestion_stays_to_review()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);
        await install.Positions.WithCriteriaAsync(sena, id, "fluent english");
        Guid[] pending = await install.SuggestedAsync(sena, id, SuggestionInstall.Typical);

        ApiResult refused = await install.AcceptAsync(sena, id, pending[1], await install.Positions.VersionAsync(sena, id));

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "criteria.duplicate"));
        SuggestionInstall.PendingIds(await install.GetAsync(sena, id)).ShouldContain(pending[1]);
        (await install.DecisionsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task S0014_AC4_accepting_with_an_outdated_version_is_refused_as_changed()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);
        Guid[] pending = await install.SuggestedAsync(sena, id, SuggestionInstall.Typical);
        uint seen = await install.Positions.VersionAsync(sena, id);
        await install.Positions.WithCriteriaAsync(sena, id, "Added meanwhile");

        ApiResult refused = await install.AcceptAsync(sena, id, pending[0], seen);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "positions.changed"));
        (await install.DecisionsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task S0014_AC5_dismissing_takes_the_suggestion_off_the_list_with_one_decision_and_no_criterion_and_it_cannot_be_decided_again()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);
        Guid[] pending = await install.SuggestedAsync(sena, id, SuggestionInstall.Typical);
        uint version = await install.Positions.VersionAsync(sena, id);

        ApiResult dismissed = await install.DismissAsync(sena, id, pending[0]);

        dismissed.Status.ShouldBe(HttpStatusCode.OK, dismissed.Body);
        SuggestionInstall.PendingIds(dismissed).ShouldBe([pending[1], pending[2]]);
        dismissed.Json.GetProperty("latest").GetProperty("dismissed").GetInt32().ShouldBe(1);
        (await install.Positions.VersionAsync(sena, id)).ShouldBe(version);
        (await install.StoredCriteriaAsync(id)).ShouldBeEmpty();
        SuggestionDecision decision = (await install.DecisionsAsync()).Single();
        (decision.Kind, decision.CriterionId).ShouldBe((SuggestionDecisionKind.Dismissed, (Guid?)null));

        ApiResult again = await install.DismissAsync(sena, id, pending[0]);
        ApiResult accept = await install.AcceptAsync(sena, id, pending[0], version);
        (again.Status, again.Code).ShouldBe((HttpStatusCode.Conflict, "criteria-suggestions.decided"));
        (accept.Status, accept.Code).ShouldBe((HttpStatusCode.Conflict, "criteria-suggestions.decided"));
        (await install.DecisionsAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task S0014_AC6_a_newer_answer_replaces_the_undecided_suggestions_and_decided_ones_and_their_criteria_stay()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);
        Guid[] first = await install.SuggestedAsync(sena, id, SuggestionInstall.Typical);
        (await install.AcceptAsync(sena, id, first[0], await install.Positions.VersionAsync(sena, id))).Status.ShouldBe(HttpStatusCode.OK);

        Guid[] second = await install.SuggestedAsync(sena, id, SuggestionInstall.Answer(("PostgreSQL in production", "required", "Interview.", "Solid experience with PostgreSQL in production.")));

        second.Length.ShouldBe(1);
        ApiResult replaced = await install.AcceptAsync(sena, id, first[1], await install.Positions.VersionAsync(sena, id));
        ApiResult replacedDismiss = await install.DismissAsync(sena, id, first[2]);
        (replaced.Status, replaced.Code).ShouldBe((HttpStatusCode.Conflict, "criteria-suggestions.replaced"));
        (replacedDismiss.Status, replacedDismiss.Code).ShouldBe((HttpStatusCode.Conflict, "criteria-suggestions.replaced"));
        (await install.Positions.CriterionTextsAsync(sena, id)).ShouldBe(["5+ years of backend development in C# and .NET"]);
        (await install.RunsAsync()).Count.ShouldBe(2);
    }

    [Fact]
    public async Task S0014_AC6_once_the_position_is_open_nothing_is_decided_and_its_criteria_keep_their_marker()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);
        Guid[] pending = await install.SuggestedAsync(sena, id, SuggestionInstall.Typical);
        (await install.AcceptAsync(sena, id, pending[0], await install.Positions.VersionAsync(sena, id))).Status.ShouldBe(HttpStatusCode.OK);
        (await install.Positions.ChangeStatusAsync(sena, id, "open", await install.Positions.VersionAsync(sena, id))).Status.ShouldBe(HttpStatusCode.OK);

        ApiResult accept = await install.AcceptAsync(sena, id, pending[1], await install.Positions.VersionAsync(sena, id));
        ApiResult dismiss = await install.DismissAsync(sena, id, pending[2]);
        ApiResult ask = await install.SuggestAsync(sena, id);

        (accept.Code, dismiss.Code, ask.Code).ShouldBe(("positions.not-draft", "positions.not-draft", "positions.not-draft"));
        (await install.Positions.GetAsync(sena, id)).Json.GetProperty("criteria").EnumerateArray().Select(c => c.GetProperty("fromSuggestion").GetBoolean()).ToArray().ShouldBe([true]);
    }

    [Theory]
    [InlineData(Application.Common.Engine.EngineUnavailableReason.InvalidAnswer)]
    [InlineData(Application.Common.Engine.EngineUnavailableReason.RateLimited)]
    [InlineData(Application.Common.Engine.EngineUnavailableReason.KeyRejected)]
    public async Task S0014_AC7_an_unavailable_engine_answers_503_with_its_reason_stores_nothing_and_an_earlier_list_stays(Application.Common.Engine.EngineUnavailableReason reason)
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);
        Guid[] earlier = await install.SuggestedAsync(sena, id, SuggestionInstall.Typical);
        if (reason == Application.Common.Engine.EngineUnavailableReason.InvalidAnswer)
        {
            // Not the shape, three times: re-asked, then unavailable (spec 0013).
            for (int i = 0; i < 3; i++)
            {
                install.Provider.Script.Enqueue("{\"suggestions\":[{\"text\":\"x\"}]}");
            }
        }
        else
        {
            install.Provider.Script.Enqueue(reason);
        }

        ApiResult unavailable = await install.SuggestAsync(sena, id);

        (unavailable.Status, unavailable.Code).ShouldBe((HttpStatusCode.ServiceUnavailable, "engine-unavailable"));
        unavailable.Json.GetProperty("reason").GetString().ShouldBe(reason.ToString());
        (await install.RunsAsync()).Count.ShouldBe(1);
        SuggestionInstall.PendingIds(await install.GetAsync(sena, id)).ShouldBe(earlier);
        (await install.StoredCriteriaAsync(id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task S0014_AC7_an_organization_without_an_engine_is_told_not_configured_and_the_provider_is_never_called()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation(), configured: false);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);

        ApiResult unavailable = await install.SuggestAsync(sena, id);

        (unavailable.Status, unavailable.Code).ShouldBe((HttpStatusCode.ServiceUnavailable, "engine-unavailable"));
        unavailable.Json.GetProperty("reason").GetString().ShouldBe("NotConfigured");
        install.Provider.Calls.ShouldBe(0);
        (await install.RunsAsync()).ShouldBeEmpty();
    }
}
