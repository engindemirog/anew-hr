using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.IntegrationKeys;
using AnewHr.Application.Features.IntegrationKeys.Commands.CreateIntegrationKey;
using AnewHr.Application.Features.IntegrationKeys.Queries.ListIntegrationKeys;
using FluentValidation.Results;
using Shouldly;

namespace AnewHr.UnitTests.IntegrationKeys;

/// <summary>Spec 0023, AC-1: the create dialog's field rules, what the request and answer print, and a key's status.</summary>
public sealed class CreateIntegrationKeyCommandTests
{
    private static readonly CreateIntegrationKeyCommandValidator Validator = new();

    private static CreateIntegrationKeyCommand Valid(string name = "Reporting warehouse", string[]? permissions = null, int days = 90, string code = "123456") =>
        new(name, permissions ?? ["ReadPositions"], days, code);

    private static string[] Errors(CreateIntegrationKeyCommand command, string property)
    {
        ValidationResult result = Validator.Validate(command);
        return [.. result.Errors.Where(e => e.PropertyName == property).Select(e => e.ErrorMessage)];
    }

    [Theory]
    [InlineData(30)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(365)]
    public void AC1_each_listed_expiry_with_a_name_a_permission_and_a_code_is_valid(int days) =>
        Validator.Validate(Valid(days: days)).IsValid.ShouldBeTrue();

    [Theory]
    [InlineData(0)]
    [InlineData(29)]
    [InlineData(31)]
    [InlineData(60)]
    [InlineData(89)]
    [InlineData(91)]
    [InlineData(179)]
    [InlineData(181)]
    [InlineData(364)]
    [InlineData(366)]
    [InlineData(-90)]
    public void AC1_an_expiry_outside_the_list_is_refused(int days) =>
        Errors(Valid(days: days), "ExpiresInDays").ShouldBe(["integration-keys.expiry-unknown"]);

    /// <summary>Fix round 1 (VERIFY F-5): the list is exactly the spec's — a value added to it is caught here.</summary>
    [Fact]
    public void AC1_the_expiry_list_is_exactly_30_90_180_and_365_days_with_90_preselected()
    {
        Domain.Identity.IntegrationKeyExpiry.AllowedDays.ShouldBe([30, 90, 180, 365]);
        Domain.Identity.IntegrationKeyExpiry.DefaultDays.ShouldBe(90);
        Enumerable.Range(-1, 400).Where(Domain.Identity.IntegrationKeyExpiry.IsAllowed).ShouldBe([30, 90, 180, 365]);
    }

    [Theory]
    [InlineData("", "validation.required")]
    [InlineData("   ", "validation.required")]
    [InlineData("Line\nbreak", "integration-keys.name-line-break")]
    [InlineData("Carriage\rreturn", "integration-keys.name-line-break")]
    [InlineData("Tab\there", "integration-keys.name-line-break")]
    public void AC1_a_blank_or_line_broken_name_is_refused(string name, string code) =>
        Errors(Valid(name), "Name").ShouldBe([code]);

    [Fact]
    public void AC1_a_name_is_at_most_100_code_points_after_trimming()
    {
        Errors(Valid("  " + new string('a', 100) + "  "), "Name").ShouldBeEmpty();
        Errors(Valid(string.Concat(Enumerable.Repeat("😀", 100))), "Name").ShouldBeEmpty("200 UTF-16 units, 100 code points");
        Errors(Valid(new string('a', 101)), "Name").ShouldBe(["validation.too-long"]);
        Errors(Valid(string.Concat(Enumerable.Repeat("😀", 101))), "Name").ShouldBe(["validation.too-long"]);
        Errors(Valid("Line\u2028separator"), "Name").ShouldBe(["integration-keys.name-line-break"]);
    }

    [Fact]
    public void AC1_permissions_are_one_or_both_of_the_fixed_list_exactly()
    {
        Errors(Valid(permissions: ["ReadPositions", "ReadApplications"]), "Permissions").ShouldBeEmpty();
        Errors(Valid(permissions: []), "Permissions").ShouldBe(["integration-keys.permission-required"]);
        Errors(new CreateIntegrationKeyCommand("x", null!, 90, "123456"), "Permissions").ShouldBe(["integration-keys.permission-required"]);
        Errors(Valid(permissions: ["readPositions"]), "Permissions").ShouldBe(["integration-keys.permission-unknown"]);
        Errors(Valid(permissions: ["FullAccess"]), "Permissions").ShouldBe(["integration-keys.permission-unknown"]);
        Errors(Valid(permissions: ["ReadPositions", "ReadPositions"]), "Permissions").ShouldBe(["integration-keys.permission-unknown"]);
    }

    [Fact]
    public void AC1_a_code_is_required()
    {
        Errors(Valid(code: ""), "Code").ShouldBe(["validation.required"]);
        Errors(new CreateIntegrationKeyCommand("x", ["ReadPositions"], 90, null!), "Code").ShouldBe(["validation.required"]);
    }

    [Fact]
    public void AC9_neither_the_request_nor_the_answer_prints_the_code_or_the_key()
    {
        Valid(code: "654321").ToString().ShouldNotContain("654321");
        new CreatedIntegrationKey(Guid.Empty, "anhr_SECRETSECRET_x").ToString().ShouldNotContain("anhr_");
    }

    [Fact]
    public void AC2_a_key_s_status_is_revoked_then_expired_then_active()
    {
        DateTimeOffset now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);
        IntegrationKeyRow Row(DateTimeOffset expires, DateTimeOffset? revoked) =>
            new(Guid.CreateVersion7(), "n", "ABCDEFGHJK01", true, false, now.AddDays(-1), "Ada", expires, revoked, revoked is null ? null : "Ada", null);

        ListIntegrationKeysQueryHandler.ViewOf(Row(now.AddSeconds(1), null), now).Status.ShouldBe(IntegrationKeyStatus.Active);
        ListIntegrationKeysQueryHandler.ViewOf(Row(now, null), now).Status.ShouldBe(IntegrationKeyStatus.Expired);
        ListIntegrationKeysQueryHandler.ViewOf(Row(now.AddDays(1), now), now).Status.ShouldBe(IntegrationKeyStatus.Revoked);
        ListIntegrationKeysQueryHandler.ViewOf(Row(now.AddDays(-1), now.AddDays(-2)), now).Status.ShouldBe(IntegrationKeyStatus.Revoked);
        ListIntegrationKeysQueryHandler.ViewOf(Row(now.AddDays(1), null), now).Permissions.ShouldBe([AnewHr.Domain.Identity.IntegrationPermission.ReadPositions]);
    }
}
