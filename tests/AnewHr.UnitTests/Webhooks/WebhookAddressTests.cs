using System.Net;
using AnewHr.Application.Common.Integrations;
using NSubstitute;
using Shouldly;

namespace AnewHr.UnitTests.Webhooks;

/// <summary>Spec 0024, AC-1 and AC-2: the address's shape, its shown form, and how its destination is judged.</summary>
public sealed class WebhookAddressTests
{
    [Theory]
    [InlineData("https://hooks.example.test/in", "hooks.example.test", 443)]
    [InlineData("https://hooks.example.test:8443/in?token=abc", "hooks.example.test", 8443)]
    [InlineData("  https://hooks.example.test/in  ", "hooks.example.test", 443)]
    [InlineData("https://93.184.215.14/in", "93.184.215.14", 443)]
    [InlineData("https://[2606:4700:4700::1111]:9443/", "2606:4700:4700::1111", 9443)]
    [InlineData("https://bücher.example.test/", "xn--bcher-kva.example.test", 443)]
    public void AC1_an_absolute_https_address_with_a_host_is_accepted(string text, string host, int port)
    {
        WebhookAddress.TryParse(text, out WebhookAddress? address, out string? error).ShouldBeTrue(error);
        address!.Host.ShouldBe(host);
        address.Port.ShouldBe(port);
        address.Text.ShouldBe(text.Trim());
    }

    [Theory]
    [InlineData(null, WebhookAddress.Required)]
    [InlineData("", WebhookAddress.Required)]
    [InlineData("   ", WebhookAddress.Required)]
    [InlineData("http://hooks.example.test/in", WebhookAddress.NotHttps)]
    [InlineData("HTTP://hooks.example.test/in", WebhookAddress.NotHttps)]
    [InlineData("ftp://hooks.example.test/in", WebhookAddress.NotHttps)]
    [InlineData("/relative/path", WebhookAddress.Invalid)]
    [InlineData("hooks.example.test/in", WebhookAddress.Invalid)]
    [InlineData("https://", WebhookAddress.Invalid)]
    [InlineData("https:///path", WebhookAddress.Invalid)]
    [InlineData("https://hooks.example.test/a b", WebhookAddress.Invalid)]
    [InlineData("https://hooks.example.test\\@10.0.0.1/", WebhookAddress.Invalid)]
    [InlineData("https://user:pass@hooks.example.test/in", WebhookAddress.UserInfo)]
    [InlineData("https://user@hooks.example.test/in", WebhookAddress.UserInfo)]
    [InlineData("https://hooks.example.test/in#part", WebhookAddress.Fragment)]
    [InlineData("https://hooks.example.test/in#", WebhookAddress.Fragment)]
    public void AC1_an_address_of_the_wrong_shape_is_refused_with_its_reason(string? text, string code)
    {
        WebhookAddress.TryParse(text, out WebhookAddress? address, out string? error).ShouldBeFalse();
        address.ShouldBeNull();
        error.ShouldBe(code);
    }

    [Fact]
    public void AC1_an_address_of_2048_characters_is_accepted_and_one_of_2049_refused()
    {
        string prefix = "https://hooks.example.test/";
        string fits = prefix + new string('a', WebhookAddress.MaxLength - prefix.Length);
        fits.Length.ShouldBe(2048);
        WebhookAddress.ErrorOf(fits).ShouldBeNull();
        WebhookAddress.ErrorOf(fits + "a").ShouldBe(WebhookAddress.TooLong);
    }

    [Theory]
    [InlineData("https://hooks.example.test/in", "https://hooks.example.test/in")]
    [InlineData("https://hooks.example.test/in?token=s3cr3t&x=1", "https://hooks.example.test/in?…")]
    [InlineData("https://hooks.example.test/?", "https://hooks.example.test/?…")]
    public void AC1_the_shown_address_never_holds_the_query_string(string text, string shown)
    {
        WebhookAddress.TryParse(text, out WebhookAddress? address, out _).ShouldBeTrue();
        address!.Display.ShouldBe(shown);
        address.ToString().ShouldBe("[address]");
        address.ToString().ShouldNotContain("s3cr3t");
    }

    private static IHostResolver Resolver(params string[] addresses)
    {
        IHostResolver resolver = Substitute.For<IHostResolver>();
        resolver.ResolveAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([.. addresses.Select(IPAddress.Parse)]);
        return resolver;
    }

    [Fact]
    public async Task AC2_a_host_resolving_only_to_public_addresses_is_allowed_with_every_address()
    {
        var destinations = new WebhookDestinations(Resolver("93.184.215.14", "2606:4700:4700::1111"), WebhookDevelopmentReceiver.None);

        DestinationCheck check = await destinations.CheckAsync("hooks.example.test", 443, TestContext.Current.CancellationToken);

        check.Verdict.ShouldBe(DestinationVerdict.Allowed);
        check.Addresses.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("10.0.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("fd00:ec2::254")]
    [InlineData("::ffff:127.0.0.1")]
    public async Task AC2_a_host_with_one_public_and_one_refused_address_is_not_allowed(string refused)
    {
        var destinations = new WebhookDestinations(Resolver("93.184.215.14", refused), WebhookDevelopmentReceiver.None);

        (await destinations.CheckAsync("hooks.example.test", 443, TestContext.Current.CancellationToken)).Verdict.ShouldBe(DestinationVerdict.NotAllowed);
    }

    [Fact]
    public async Task AC2_a_host_that_does_not_resolve_is_not_found()
    {
        var destinations = new WebhookDestinations(Resolver(), WebhookDevelopmentReceiver.None);

        (await destinations.CheckAsync("missing.example.test", 443, TestContext.Current.CancellationToken)).Verdict.ShouldBe(DestinationVerdict.HostNotFound);
    }

    [Fact]
    public async Task AC2_a_resolution_slower_than_5_seconds_counts_as_not_found()
    {
        IHostResolver resolver = Substitute.For<IHostResolver>();
        resolver.ResolveAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await Task.Delay(Timeout.Infinite, call.Arg<CancellationToken>());
                return (IReadOnlyList<IPAddress>)[];
            });
        var destinations = new WebhookDestinations(resolver, WebhookDevelopmentReceiver.None);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        (await destinations.CheckAsync("slow.example.test", 443, TestContext.Current.CancellationToken)).Verdict.ShouldBe(DestinationVerdict.HostNotFound);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(9));
        watch.Elapsed.ShouldBeGreaterThanOrEqualTo(TimeSpan.FromSeconds(4.5));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("[::1]")]
    [InlineData("10.0.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("::ffff:10.0.0.1")]
    [InlineData("64:ff9b::a00:1")]
    [InlineData("2002:a00:1::")]
    [InlineData("2001:0:a00:1::")]
    public async Task AC2_an_ip_literal_in_a_refused_range_is_not_allowed_without_asking_a_resolver(string literal)
    {
        IHostResolver resolver = Resolver("93.184.215.14");
        var destinations = new WebhookDestinations(resolver, WebhookDevelopmentReceiver.None);

        (await destinations.CheckAsync(literal, 443, TestContext.Current.CancellationToken)).Verdict.ShouldBe(DestinationVerdict.NotAllowed);
        await resolver.DidNotReceiveWithAnyArgs().ResolveAsync(default!, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("LOCALHOST")]
    [InlineData("localhost.")]
    [InlineData("api.localhost")]
    public async Task AC2_localhost_is_refused_even_when_a_resolver_would_answer_a_public_address(string host)
    {
        var destinations = new WebhookDestinations(Resolver("93.184.215.14"), WebhookDevelopmentReceiver.None);

        (await destinations.CheckAsync(host, 443, TestContext.Current.CancellationToken)).Verdict.ShouldBe(DestinationVerdict.NotAllowed);
    }
}
