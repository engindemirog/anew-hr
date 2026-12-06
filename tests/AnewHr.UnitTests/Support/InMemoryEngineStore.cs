using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Engine;

namespace AnewHr.UnitTests.Support;

/// <summary>
/// An in-memory stand-in for the engine's ports (spec 0013): the set-ups of every organization, read for the signed-in
/// one only as the tenant filter would; the audit log; the unit of work. A set-up's version changes with every saved
/// change; a failed transaction drops what was not saved. Engine entries are visible only once saved.
/// </summary>
public sealed class InMemoryEngineStore(ICurrentUser currentUser) : IEngineProviderSetupRepository, IAuditLog, IUnitOfWork
{
    private readonly Dictionary<Guid, EngineProviderSetup> _setups = [];
    private readonly Dictionary<Guid, uint> _versions = [];
    private readonly List<(AuditLogEntry Entry, AuditEngineDetail Detail)> _pending = [];
    private readonly List<EngineProviderSetup> _added = [];
    private readonly List<EngineProviderSetup> _removed = [];
    private readonly Dictionary<EngineProviderSetup, string> _loaded = [];
    private uint _nextVersion = 700;

    public ICurrentUser CurrentUser { get; set; } = currentUser;

    public List<(AuditLogEntry Entry, AuditEngineDetail Detail)> Entries { get; } = [];

    /// <summary>Set to make the next save find the row changed by someone else, as PostgreSQL's <c>xmin</c> check would.</summary>
    public bool ChangedOnNextSave { get; set; }

    public int Saves { get; private set; }

    public IReadOnlyDictionary<Guid, EngineProviderSetup> Setups => _setups;

    /// <summary>A set-up stored directly, as if saved earlier.</summary>
    public EngineProviderSetup Seed(EngineProviderSetup setup)
    {
        _setups[setup.TenantId] = setup;
        _versions[setup.TenantId] = ++_nextVersion;
        return setup;
    }

    /// <summary>Someone else saved a change to the organization's set-up: it has a new version.</summary>
    public void ChangeElsewhere(Guid tenantId) => _versions[tenantId] = ++_nextVersion;

    public Task<EngineProviderSetup?> FindAsync(CancellationToken cancellationToken)
    {
        EngineProviderSetup? setup = CurrentUser.TenantId is { } tenant && _setups.TryGetValue(tenant, out EngineProviderSetup? found) ? found : null;
        if (setup is not null)
        {
            _loaded.TryAdd(setup, StateOf(setup));
        }

        return Task.FromResult(setup);
    }

    public void Add(EngineProviderSetup setup) => _added.Add(setup);

    public void Remove(EngineProviderSetup setup) => _removed.Add(setup);

    public uint VersionOf(EngineProviderSetup setup) => _versions.TryGetValue(setup.TenantId, out uint version) && (_setups.GetValueOrDefault(setup.TenantId) == setup) ? version : 0;

    public Task<bool> TryRecordTestAsync(Guid tenantId, uint testedVersion, ConnectionTestOutcome outcome, DateTimeOffset at, CancellationToken cancellationToken)
    {
        if (!_setups.TryGetValue(tenantId, out EngineProviderSetup? setup) || _versions[tenantId] != testedVersion)
        {
            return Task.FromResult(false);
        }

        setup.RecordTest(outcome, at);
        _versions[tenantId] = ++_nextVersion;
        return Task.FromResult(true);
    }

    public void Append(AuditLogEntry entry, AuditRationale? rationale) =>
        throw new InvalidOperationException("The engine appends no decision on an application.");

    public void Append(AuditLogEntry entry, AuditEngineDetail detail)
    {
        if (!entry.Action.IsEngineAction() || detail.AuditEntryId != entry.Id)
        {
            throw new ArgumentException("Engine details belong to their own engine entry.", nameof(detail));
        }

        _pending.Add((entry, detail));
    }

    public void Append(AuditLogEntry entry, AuditExportDetail detail) =>
        throw new InvalidOperationException("The engine appends no export.");

    public void Append(AuditLogEntry entry, AuditImportDetail detail) =>
        throw new InvalidOperationException("The engine appends no import.");

    private int _transactions;

    /// <summary>True while a <see cref="InTransactionAsync"/> runs (spec 0014, B-85 guard).</summary>
    public bool HasOpenTransaction => _transactions > 0;

    /// <summary>An appended entry, an added or a removed set-up not saved yet (spec 0014, B-85 guard).</summary>
    public bool HasPendingChanges => _pending.Count > 0 || _added.Count > 0 || _removed.Count > 0;

    public async Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        _transactions++;
        try
        {
            return await work(cancellationToken);
        }
        catch
        {
            _pending.Clear();
            _added.Clear();
            _removed.Clear();
            throw;
        }
        finally
        {
            _transactions--;
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        if (ChangedOnNextSave)
        {
            ChangedOnNextSave = false;
            _pending.Clear();
            throw new ConflictException(ConflictException.Concurrent);
        }

        foreach (EngineProviderSetup setup in _added)
        {
            if (_setups.ContainsKey(setup.TenantId))
            {
                _pending.Clear();
                _added.Clear();
                throw new ConflictException(ConflictException.Concurrent);
            }

            _setups[setup.TenantId] = setup;
        }

        foreach (EngineProviderSetup setup in _removed)
        {
            _setups.Remove(setup.TenantId);
            _versions.Remove(setup.TenantId);
        }

        // A saved change gives the set-up a new version, as xmin would; a set-up loaded but unchanged keeps its own.
        foreach (EngineProviderSetup setup in _loaded.Where(l => l.Value != StateOf(l.Key)).Select(l => l.Key).Concat(_added)
            .Where(s => _setups.GetValueOrDefault(s.TenantId) == s))
        {
            _versions[setup.TenantId] = ++_nextVersion;
        }

        Saves++;
        Entries.AddRange(_pending);
        _pending.Clear();
        _added.Clear();
        _removed.Clear();
        _loaded.Clear();
        return Task.CompletedTask;
    }

    private static string StateOf(EngineProviderSetup setup) =>
        $"{setup.Model}|{setup.ProtectedKey}|{setup.KeyLastFour}|{setup.LastTestOutcome}|{setup.LastTestedAt:O}|{setup.UpdatedAt:O}";
}
