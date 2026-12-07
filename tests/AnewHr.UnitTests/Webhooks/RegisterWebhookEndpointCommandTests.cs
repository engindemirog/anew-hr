using AnewHr.Application.Common.Integrations;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Webhooks;
using AnewHr.Application.Features.Webhooks.Commands.EnableWebhookEndpoint;
using AnewHr.Application.Features.Webhooks.Commands.RegisterWebhookEndpoint;
using AnewHr.Domain.Integrations;
using FluentValidation.Results;
using Shouldly;

namespace AnewHr.UnitTests.Webhooks;

/// <summary>Spec 0024, AC-1: the register dialog's field rules, what the requests and answers print, and the list's view.</summary>
public sealed class RegisterWebhookEndpointCommandTests
{
    private static readonly RegisterWebhookEndpointCommandValidator Validator = new();

    private static RegisterWebhookEndpointCommand Valid(string name = "Reporting warehouse", string url = "https://hooks.example.test/in", string[]? events = null, string code = "123456") =>
        new(name, url, events ?? ["ApplicationCreated"], code);

    private static string[] Errors(RegisterWebhookEndpointCommand command, string property)
    {
        ValidationResult result = Validator.Validate(command);
        return [.. result.Errors.Where(e => e.PropertyName == property).Select(e => e.ErrorMessage)];
    }

    [Fact]
    public void AC1_a_name_an_https_address_an_event_and_a_code_are_valid()
    {
        Validator.Validate(Valid()).IsValid.ShouldBeTrue();
        Validator.Validate(Valid(events: ["ApplicationCreated", "ApplicationStageChanged"])).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData("", "validation.required")]
    [InlineData("   ", "validation.required")]
    [InlineData("Line\nbreak", "webhooks.name-line-break")]
    [InlineData("Tab\there", "webhooks.name-line-break")]
    [InlineData("Line\u2028separator", "webhooks.name-line-break")]
    public void AC1_a_blank_or_line_broken_name_is_refused(string name, string code) =>
        Errors(Valid(name), "Name").ShouldBe([code]);

    [Fact]
    public void AC1_a_name_is_at_most_100_code_points_after_trimming()
    {
        Errors(Valid("  " + new string('a', 100) + "  "), "Name").ShouldBeEmpty();
        Errors(Valid(string.Concat(Enumerable.Repeat("😀", 100))), "Name").ShouldBeEmpty("200 UTF-16 units, 100 code points");
        Errors(Valid(new string('a', 101)), "Name").ShouldBe(["validation.too-long"]);
    }

    [Theory]
    [InlineData("", "validation.required")]
    [InlineData("http://hooks.example.test/in", "webhooks.address-not-https")]
    [InlineData("https://user:pw@hooks.example.test/in", "webhooks.address-user-info")]
    [InlineData("https://hooks.example.test/in#part", "webhooks.address-fragment")]
    [InlineData("not an address", "webhooks.address-invalid")]
    public void AC1_an_address_is_checked_by_its_own_rules(string url, string code) =>
        Errors(Valid(url: url), "Url").ShouldBe([code]);

    [Fact]
    public void AC1_an_address_is_at_most_2048_characters() =>
        Errors(Valid(url: "https://hooks.example.test/" + new string('a', 2048)), "Url").ShouldBe(["validation.too-long"]);

    [Fact]
    public void AC1_events_are_one_or_both_of_the_fixed_list_exactly()
    {
        Errors(Valid(events: []), "Events").ShouldBe(["webhooks.event-required"]);
        Errors(new RegisterWebhookEndpointCommand("x", "https://hooks.example.test/in", null!, "123456"), "Events").ShouldBe(["webhooks.event-required"]);
        Errors(Valid(events: ["applicationCreated"]), "Events").ShouldBe(["webhooks.event-unknown"]);
        Errors(Valid(events: ["application.created"]), "Events").ShouldBe(["webhooks.event-unknown"]);
        Errors(Valid(events: ["ApplicationCreated", "ApplicationCreated"]), "Events").ShouldBe(["webhooks.event-unknown"]);
    }

    [Fact]
    public void AC1_a_code_is_required_to_register_and_to_enable()
    {
        Errors(Valid(code: ""), "Code").ShouldBe(["validation.required"]);
        new EnableWebhookEndpointCommandValidator().Validate(new EnableWebhookEndpointCommand(Guid.Empty, " ")).Errors.Select(e => e.ErrorMessage).ShouldBe(["validation.required"]);
    }

    [Fact]
    public void AC9_no_request_or_answer_prints_the_code_the_address_or_the_secret()
    {
        string printed = Valid(url: "https://hooks.example.test/in?token=QUERYSECRET", code: "654321").ToString();
        printed.ShouldNotContain("654321");
        printed.ShouldNotContain("hooks.example.test");
        printed.ShouldNotContain("QUERYSECRET");
        new EnableWebhookEndpointCommand(Guid.Empty, "654321").ToString().ShouldNotContain("654321");
        new RegisteredWebhookEndpoint(Guid.Empty, "anhr_whsec_SECRET").ToString().ShouldNotContain("anhr_whsec_");
    }

    [Fact]
    public void AC1_the_list_shows_the_address_without_its_query_string_and_the_events_subscribed()
    {
        var row = new WebhookEndpointRow(
            Guid.CreateVersion7(), "n", "https://hooks.example.test/in?token=QUERYSECRET", false, true, DateTimeOffset.UnixEpoch, "Ada", WebhookEndpointStatus.Active, null, null, null, null);

        WebhookEndpointView view = WebhookEndpointView.Of(row);

        view.Address.ShouldBe("https://hooks.example.test/in?…");
        view.Events.ShouldBe([WebhookEventType.ApplicationStageChanged]);
        view.ToString().ShouldNotContain("QUERYSECRET");
        row.ToString().ShouldNotContain("QUERYSECRET");
        WebhookAddress.DisplayOf("https://hooks.example.test/in").ShouldBe("https://hooks.example.test/in");
    }
}
