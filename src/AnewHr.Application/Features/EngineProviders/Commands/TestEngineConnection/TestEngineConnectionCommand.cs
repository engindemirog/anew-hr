using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Services;
using AnewHr.Domain.Engine;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.EngineProviders.Commands.TestEngineConnection;

/// <summary>
/// An Administrator tests the connection (spec 0013, Requirement 5, AC-4): the provider is asked whether the key works
/// and the model is available, with no prompt and no organization data. The outcome is kept with its time only if the
/// set-up is still the one tested; the tester sees it either way. One audit entry per test (AC-8). With no set-up the
/// test is refused (and appends nothing).
/// </summary>
public sealed record TestEngineConnectionCommand(uint Version) : IRequest<TestEngineConnectionResponse>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

/// <param name="Kept">False when the key or model changed while the test ran: the outcome is shown, not kept.</param>
public sealed record TestEngineConnectionResponse(ConnectionTestOutcome Outcome, DateTimeOffset TestedAt, bool Kept);

public sealed class TestEngineConnectionCommandHandler(
    EngineProviderManagement management,
    IEnumerable<IEngineProviderAdapter> adapters,
    IProductVersionProvider productVersion) : IRequestHandler<TestEngineConnectionCommand, TestEngineConnectionResponse>
{
    /// <summary>The version of the connection test's "instructions": it sends none, so this names the check itself.</summary>
    public const string CheckVersion = "connection-test-1";

    public async Task<TestEngineConnectionResponse> Handle(TestEngineConnectionCommand request, CancellationToken cancellationToken)
    {
        EngineProviderSetup setup = await management.FindAsync(cancellationToken) ?? throw new ConflictException(ConflictException.EngineProviderNotConfigured);
        uint version = management.Setups.VersionOf(setup);
        if (version != request.Version)
        {
            throw new ConflictException(ConflictException.EngineProviderChanged);
        }

        long started = management.Clock.GetTimestamp();
        ConnectionTestOutcome outcome;
        int attempts = 0;

        // A stored key copied from another organization does not decrypt here: rejected without reaching the provider (AC-3).
        if (management.Unprotect(setup) is not { } key)
        {
            outcome = ConnectionTestOutcome.KeyRejected;
        }
        else
        {
            attempts = 1;
            try
            {
                outcome = await adapters.Single(a => a.Provider == setup.Provider).TestConnectionAsync(setup.Model, key, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                await management.RecordTestAsync(setup, EngineOutcome.Cancelled, attempts, management.Clock.GetElapsedTime(started), EngineVersion());
                throw;
            }
        }

        await management.RecordTestAsync(setup, OutcomeOf(outcome), attempts, management.Clock.GetElapsedTime(started), EngineVersion());
        // Cut to microseconds, the precision PostgreSQL stores: the answer is the value a later read gives back (VERIFY Info-4).
        DateTimeOffset now = management.Clock.GetUtcNow();
        DateTimeOffset testedAt = now.AddTicks(-(now.UtcTicks % TimeSpan.TicksPerMicrosecond));
        bool kept = await management.Setups.TryRecordTestAsync(management.TenantId, version, outcome, testedAt, CancellationToken.None);
        return new TestEngineConnectionResponse(outcome, testedAt, kept);
    }

    private string EngineVersion() => EngineVersions.Of(productVersion.Version, CheckVersion);

    private static EngineOutcome OutcomeOf(ConnectionTestOutcome outcome) => outcome switch
    {
        ConnectionTestOutcome.Connected => EngineOutcome.Succeeded,
        ConnectionTestOutcome.KeyRejected => EngineOutcome.KeyRejected,
        ConnectionTestOutcome.ModelNotAvailable => EngineOutcome.ModelNotAvailable,
        ConnectionTestOutcome.RateLimited => EngineOutcome.RateLimited,
        _ => EngineOutcome.Unreachable,
    };
}
