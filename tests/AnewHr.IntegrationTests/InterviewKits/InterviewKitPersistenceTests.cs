using AnewHr.IntegrationTests.Support;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.InterviewKits;

/// <summary>
/// Spec 0018, S3 and S6 on PostgreSQL: a suggestion's sealed words are never updated (only deleted with their CV, see
/// <see cref="InterviewKitEndpointTests"/>), and the database refuses a kit question the validator would refuse.
/// </summary>
[Trait("Category", "Integration")]
public sealed class InterviewKitPersistenceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task S3_suggestion_words_are_never_updated_by_the_application_or_the_owner_identity()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var kits = new KitApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        await kits.SuggestedAsync(sena, ready.Application);
        byte[][] before = [.. (await kits.TextsAsync()).OrderBy(t => t.SuggestionId).Select(t => t.Sealed)];

        foreach (string identity in new[] { install.ConnectionString, TestIdentities.OwnerOf(install.ConnectionString) })
        {
            PostgresException refused = await Should.ThrowAsync<PostgresException>(
                () => TestIdentities.ExecuteAsync(identity, "UPDATE interview_question_suggestion_texts SET sealed = '\\x00'"));
            (refused.SqlState, refused.MessageText).ShouldBe((PostgresErrorCodes.InsufficientPrivilege, "interview_question_suggestion_texts is never updated"));
        }

        (await kits.TextsAsync()).OrderBy(t => t.SuggestionId).Select(t => t.Sealed).ShouldBe(before);
    }

    [Theory]
    [InlineData("'Short?'", "NULL")]
    [InlineData("E'How did you\nscale it, exactly?'", "NULL")]
    [InlineData("' Padded question here?'", "NULL")]
    [InlineData("'How did you scale the pipeline?'", "'short'")]
    public async Task S6_the_database_refuses_a_kit_question_outside_the_length_and_line_rules(string question, string listenFor)
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);

        PostgresException refused = await Should.ThrowAsync<PostgresException>(() => TestIdentities.ExecuteAsync(
            install.ConnectionString,
            $"""
            INSERT INTO interview_kit_questions (id, tenant_id, application_id, criterion_id, origin, suggestion_id, question, listen_for, added_by_user_id, added_at)
            SELECT gen_random_uuid(), a.tenant_id, a.id, '{ready.CriterionIds[0]}', 'Human', NULL, {question}, {listenFor}, a.created_by_user_id, now()
            FROM applications a WHERE a.id = '{ready.Application}'
            """));
        refused.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
    }
}
