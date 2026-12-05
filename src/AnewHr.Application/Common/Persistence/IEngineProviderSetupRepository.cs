using AnewHr.Domain.Engine;

namespace AnewHr.Application.Common.Persistence;

/// <summary>The organization's engine provider set-up (spec 0013): at most one, read through the tenant filter (A7).</summary>
public interface IEngineProviderSetupRepository
{
    /// <summary>The signed-in organization's set-up, tracked; none when it has none.</summary>
    Task<EngineProviderSetup?> FindAsync(CancellationToken cancellationToken);

    void Add(EngineProviderSetup setup);

    /// <summary>Deletes the row, and with it the stored key, for good when saved (Requirement 2).</summary>
    void Remove(EngineProviderSetup setup);

    /// <summary>The row version (PostgreSQL <c>xmin</c>) the set-up was loaded with or last saved as.</summary>
    uint VersionOf(EngineProviderSetup setup);

    /// <summary>
    /// Keeps a connection test's outcome only if the set-up is still the version that was tested: one conditional
    /// update. False when the key or model changed (or the set-up was removed) while the test ran (AC-4).
    /// </summary>
    Task<bool> TryRecordTestAsync(Guid tenantId, uint testedVersion, ConnectionTestOutcome outcome, DateTimeOffset at, CancellationToken cancellationToken);
}
