using System.Net;
using System.Text.Json;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Candidates;

/// <summary>
/// Spec 0010, AC-7 (S2, BR-04): every view of a position's applications is masked by the server, for HR and for
/// the Hiring Manager the position names; the raw answer holds no name, e-mail or phone of any candidate.
/// </summary>
[Trait("Category", "Integration")]
public sealed class PositionApplicationsEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly (string Name, string Email, string Phone)[] People =
    [
        ("Ömer Belirgin", "omer.belirgin@private.test", "+90 533 111 22 33"),
        ("Leyla Seçkin", "leyla.seckin@private.test", "+90 534 444 55 66"),
    ];

    [Theory]
    [InlineData("sena@acme.test")]
    [InlineData("mert@acme.test")]
    [InlineData("hilal@acme.test")]
    public async Task AC7_the_applications_answer_is_masked_for_every_role_and_holds_no_name_e_mail_or_phone(string email)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var candidates = new CandidateApi(install.Auth, install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await install.Positions.InStatusAsync(sena, PositionStatus.Open, install.Hilal.Id);
        foreach ((string name, string mail, string phone) in People)
        {
            Guid id = await candidates.RecordedAsync(sena, fullName: name, email: mail, phone: phone);
            (await candidates.AddApplicationAsync(sena, id, position)).Status.ShouldBe(HttpStatusCode.OK);
            install.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        ApiResult answer = await candidates.PositionApplicationsAsync(await install.TokenAsync(email), position);

        answer.Status.ShouldBe(HttpStatusCode.OK, answer.Body);
        // System.Text.Json escapes '+' and non-ASCII ("\u002B90", "\u00D6mer"), so the raw body alone proves nothing for
        // such text: every property name and string value is decoded and searched, the phone also as its digits only.
        string[] texts = [.. DecodedStrings(answer.Json)];
        foreach ((string name, string mail, string phone) in People)
        {
            foreach (string part in name.Split(' ').Append(mail).Append(phone).Append(mail.Split('@')[0]))
            {
                answer.Body.ShouldNotContain(part, Case.Insensitive);
                texts.ShouldAllBe(text => !text.Contains(part, StringComparison.OrdinalIgnoreCase), $"no decoded value may hold \"{part}\"");
            }

            string digits = DigitsOf(phone);
            texts.ShouldAllBe(text => !DigitsOf(text).Contains(digits), $"no decoded value may hold the phone's digits {digits}");
        }

        JsonElement[] applications = [.. answer.Json.GetProperty("applications").EnumerateArray()];
        applications.Select(a => a.GetProperty("candidateBusinessId").GetString()).ShouldBe(["A-0002", "A-0001"]); // newest first
        foreach (JsonElement application in applications)
        {
            application.EnumerateObject().Select(p => p.Name).ShouldBe(["id", "candidateBusinessId", "stage", "masked", "appliedAt"]);
            application.GetProperty("stage").GetString().ShouldBe("Screening");
            application.GetProperty("masked").GetBoolean().ShouldBeTrue();
        }
    }

    [Fact]
    public async Task AC7_a_hiring_manager_gets_not_found_for_a_position_not_naming_them_exactly_as_an_unknown_one()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var candidates = new CandidateApi(install.Auth, install);
        string sena = await install.TokenAsync("sena@acme.test");
        string hilal = await install.TokenAsync("hilal@acme.test");
        Guid oyas = await install.Positions.InStatusAsync(sena, PositionStatus.Open, install.Oya.Id);
        Guid nobodys = await install.Positions.InStatusAsync(sena, PositionStatus.Open);
        Guid candidate = await candidates.RecordedAsync(sena);
        await candidates.AddApplicationAsync(sena, candidate, oyas);

        ApiResult unknown = await candidates.PositionApplicationsAsync(hilal, Guid.NewGuid());
        foreach (Guid other in new[] { oyas, nobodys })
        {
            ApiResult hidden = await candidates.PositionApplicationsAsync(hilal, other);
            (hidden.Status, hidden.Code, WithoutTrace(hidden.Body)).ShouldBe((HttpStatusCode.NotFound, "not-found", WithoutTrace(unknown.Body)), "exactly as an unknown id");
        }
    }

    [Fact]
    public async Task AC7_a_draft_or_closed_positions_applications_answer_an_empty_list_or_the_ones_that_stay()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var candidates = new CandidateApi(install.Auth, install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid draft = await install.Positions.InStatusAsync(sena, PositionStatus.Draft);
        Guid position = await install.Positions.InStatusAsync(sena, PositionStatus.Open);
        Guid candidate = await candidates.RecordedAsync(sena);
        await candidates.AddApplicationAsync(sena, candidate, position);
        (await install.Positions.ChangeStatusAsync(sena, position, "close", await install.Positions.VersionAsync(sena, position))).Status.ShouldBe(HttpStatusCode.OK);

        (await candidates.PositionApplicationsAsync(sena, draft)).Json.GetProperty("applications").GetArrayLength().ShouldBe(0);
        (await candidates.PositionApplicationsAsync(sena, position)).Json.GetProperty("applications").GetArrayLength().ShouldBe(1); // applications of a closed position stay
    }

    private static IEnumerable<string> DecodedStrings(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().SelectMany(p => DecodedStrings(p.Value).Prepend(p.Name)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(DecodedStrings),
        JsonValueKind.String => [element.GetString()!],
        _ => [element.GetRawText()],
    };

    private static string DigitsOf(string text) => new([.. text.Where(char.IsAsciiDigit)]);

    private static string WithoutTrace(string body) => System.Text.RegularExpressions.Regex.Replace(body, "\"traceId\":\"[^\"]*\"", string.Empty);
}
