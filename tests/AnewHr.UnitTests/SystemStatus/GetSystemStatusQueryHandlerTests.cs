using AnewHr.Application.Common.Services;
using AnewHr.Application.Features.SystemStatus.Queries.GetSystemStatus;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;

namespace AnewHr.UnitTests.SystemStatus;

public sealed class GetSystemStatusQueryHandlerTests
{
    private const string ProductVersion = "9.8.7";
    private readonly IDatabaseHealthProbe _probe = Substitute.For<IDatabaseHealthProbe>();
    private readonly IProductVersionProvider _version = Substitute.For<IProductVersionProvider>();
    private readonly FakeTimeProvider _time = new();

    public GetSystemStatusQueryHandlerTests() => _version.Version.Returns(ProductVersion);

    private GetSystemStatusQueryHandler CreateHandler() =>
        new(_probe, _version, _time, NullLogger<GetSystemStatusQueryHandler>.Instance);

    [Fact]
    public async Task Reachable_database_reports_healthy_with_version()
    {
        _probe.CanConnectAsync(Arg.Any<CancellationToken>()).Returns(true);

        GetSystemStatusResponse response = await CreateHandler().Handle(new GetSystemStatusQuery(), TestContext.Current.CancellationToken);

        response.ShouldBe(new GetSystemStatusResponse(SystemHealth.Healthy, ProductVersion, DatabaseState.Reachable));
    }

    [Fact]
    public async Task Unreachable_database_reports_degraded()
    {
        _probe.CanConnectAsync(Arg.Any<CancellationToken>()).Returns(false);

        GetSystemStatusResponse response = await CreateHandler().Handle(new GetSystemStatusQuery(), TestContext.Current.CancellationToken);

        response.ShouldBe(new GetSystemStatusResponse(SystemHealth.Degraded, ProductVersion, DatabaseState.Unreachable));
    }

    [Fact]
    public async Task Probe_failure_reports_unreachable_and_does_not_throw()
    {
        _probe.CanConnectAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Host=secret-db;Password=hunter2"));

        GetSystemStatusResponse response = await CreateHandler().Handle(new GetSystemStatusQuery(), TestContext.Current.CancellationToken);

        response.ShouldBe(new GetSystemStatusResponse(SystemHealth.Degraded, ProductVersion, DatabaseState.Unreachable));
    }

    [Fact]
    public async Task Probe_timeout_reports_unreachable_within_limit()
    {
        CancellationToken probeToken = default;
        _probe.CanConnectAsync(Arg.Do<CancellationToken>(t => probeToken = t))
            .Returns(new TaskCompletionSource<bool>().Task);

        Task<GetSystemStatusResponse> pending = CreateHandler().Handle(new GetSystemStatusQuery(), TestContext.Current.CancellationToken);
        _time.Advance(GetSystemStatusQueryHandler.DatabaseProbeLimit - TimeSpan.FromMilliseconds(1));
        pending.IsCompleted.ShouldBeFalse("the probe still has time to answer");

        _time.Advance(TimeSpan.FromMilliseconds(1));
        GetSystemStatusResponse response = await pending;

        response.ShouldBe(new GetSystemStatusResponse(SystemHealth.Degraded, ProductVersion, DatabaseState.Unreachable));
        probeToken.IsCancellationRequested.ShouldBeTrue("the abandoned probe is cancelled, not left running");
    }

    [Fact]
    public void Probe_limit_is_three_seconds() =>
        GetSystemStatusQueryHandler.DatabaseProbeLimit.ShouldBe(TimeSpan.FromSeconds(3));
}
