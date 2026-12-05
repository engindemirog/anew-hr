using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;

namespace AnewHr.UnitTests.Support;

/// <summary>
/// An in-memory stand-in for the position ports of one organization. New rows become visible on save,
/// a saved change gives the position a new version, and a failed transaction gives its numbers back, as
/// with PostgreSQL.
/// </summary>
public sealed class InMemoryPositionStore
    : IPositionRepository, IPositionNumberAllocator, IPositionChangeLog, ICriterionChangeLog, IStaffDirectory, ICriteriaSuggestionRepository, ISuggestionDecisionLog, IUnitOfWork
{
    private int _openTransactions;
    private readonly List<object> _pending = [];
    private readonly Dictionary<Guid, uint> _versions = [];
    private readonly Dictionary<Guid, uint> _loadedVersions = [];
    private uint _nextVersion = 100;

    public List<Position> Positions { get; } = [];

    public List<PositionChangeRecord> ChangeRecords { get; } = [];

    public List<CriterionChangeRecord> CriterionRecords { get; } = [];

    /// <summary>Spec 0014: the stored engine answers, oldest first, and the decisions on their suggestions.</summary>
    public List<CriteriaSuggestionRun> SuggestionRuns { get; } = [];

    public List<SuggestionDecision> Decisions { get; } = [];

    /// <summary>Set to have a position's status change under the store's row lock, as another session's commit would (spec 0014).</summary>
    public Action<Guid>? OnSuggestionLock { get; set; }

    /// <summary>What the store was asked, in order (<c>lock:</c>, <c>find:</c>, <c>save</c>): the lock order of a change.</summary>
    public List<string> Calls { get; } = [];

    /// <summary>The organization's staff, as Identity's directory sees them.</summary>
    public List<User> Staff { get; } = [];

    /// <summary>The last number given per organization and year.</summary>
    public Dictionary<(Guid TenantId, int Year), int> Counters { get; } = [];

    public int Saves { get; private set; }

    public int Transactions { get; private set; }

    /// <summary>Set to make the next save find the row changed by someone else, as PostgreSQL's row-version check would.</summary>
    public bool ChangedOnNextSave { get; set; }

    /// <summary>Someone else saved a change to the position: it has a new version.</summary>
    public void ChangeElsewhere(Position position) => _versions[position.Id] = ++_nextVersion;

    public void Add(Position position) => _pending.Add(position);

    public Task LockAsync(Guid id, CancellationToken cancellationToken)
    {
        Calls.Add($"lock:{id}");
        return Task.CompletedTask;
    }

    public Task<Position?> FindAsync(Guid id, PositionScope scope, CancellationToken cancellationToken)
    {
        Calls.Add($"find:{id}");
        Position? found = Positions.Find(p => p.Id == id && InScope(p, scope));
        if (found is not null)
        {
            _loadedVersions[found.Id] = _versions[found.Id];
        }

        return Task.FromResult(found);
    }

    public Task<IReadOnlyList<Position>> ListAsync(PositionScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Position>>(
            Positions.Where(p => InScope(p, scope)).OrderByDescending(p => p.Year).ThenByDescending(p => p.Number).ToList());

    public uint VersionOf(Position position) => _loadedVersions.TryGetValue(position.Id, out uint loaded) ? loaded : _versions[position.Id];

    public Task<int> NextAsync(Guid tenantId, int year, CancellationToken cancellationToken)
    {
        int next = Counters.GetValueOrDefault((tenantId, year)) + 1;
        Counters[(tenantId, year)] = next;
        return Task.FromResult(next);
    }

    public void Append(PositionChangeRecord record) => _pending.Add(record);

    public void Append(CriterionChangeRecord record) => _pending.Add(record);

    public Task<bool> IsActiveHiringManagerAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Staff.Exists(u => u.Id == userId && u.Role == Role.HiringManager && u.Status == UserStatus.Active));

    public Task<IReadOnlyList<StaffMember>> ListActiveHiringManagersAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StaffMember>>(
            Staff.Where(u => u.Role == Role.HiringManager && u.Status == UserStatus.Active)
                .OrderBy(u => u.FullName, StringComparer.Ordinal)
                .Select(u => new StaffMember(u.Id, u.FullName))
                .ToList());

    public Task<IReadOnlyDictionary<Guid, string>> FullNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(Staff.Where(u => userIds.Contains(u.Id)).ToDictionary(u => u.Id, u => u.FullName));

    // What the engine gateway's guard reads (spec 0014, B-85): a converter must call it outside any transaction.
    public bool HasOpenTransaction => _openTransactions > 0;

    public bool HasPendingChanges => _pending.Count > 0;

    public void Add(CriteriaSuggestionRun run) => _pending.Add(run);

    public void Append(SuggestionDecision decision) => _pending.Add(decision);

    public Task<PositionStatus?> LockPositionStatusAsync(Guid positionId, CancellationToken cancellationToken)
    {
        Calls.Add($"lock-status:{positionId}");
        OnSuggestionLock?.Invoke(positionId);
        return Task.FromResult(Positions.Find(p => p.Id == positionId)?.Status);
    }

    public Task<CriteriaSuggestionRun?> NewestAsync(Guid positionId, CancellationToken cancellationToken) =>
        Task.FromResult(SuggestionRuns.LastOrDefault(r => r.PositionId == positionId));

    public Task<IReadOnlyDictionary<Guid, SuggestionDecisionKind>> DecisionsAsync(IReadOnlyCollection<Guid> suggestionIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, SuggestionDecisionKind>>(
            Decisions.Where(d => suggestionIds.Contains(d.SuggestionId)).ToDictionary(d => d.SuggestionId, d => d.Kind));

    public Task<SuggestionState?> FindAsync(Guid positionId, Guid suggestionId, CancellationToken cancellationToken)
    {
        CriteriaSuggestionRun? run = SuggestionRuns.Find(r => r.PositionId == positionId && r.Suggestions.Any(s => s.Id == suggestionId));
        return Task.FromResult(run is null
            ? null
            : new SuggestionState(
                run.Suggestions.Single(s => s.Id == suggestionId),
                ReferenceEquals(run, SuggestionRuns.Last(r => r.PositionId == positionId)),
                Decisions.Exists(d => d.SuggestionId == suggestionId)));
    }

    public async Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        Transactions++;
        _openTransactions++;
        var counters = new Dictionary<(Guid, int), int>(Counters);
        try
        {
            return await work(cancellationToken);
        }
        catch
        {
            // A rollback gives the numbers back (AC-2) and drops what was not saved.
            Counters.Clear();
            foreach (KeyValuePair<(Guid, int), int> counter in counters)
            {
                Counters[counter.Key] = counter.Value;
            }

            _pending.Clear();
            throw;
        }
        finally
        {
            _openTransactions--;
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

        Calls.Add("save");

        // Every loaded position counts as changed by this save, as EF's tracked entities would be when modified.
        foreach (Guid loaded in _loadedVersions.Keys)
        {
            _versions[loaded] = ++_nextVersion;
        }

        _loadedVersions.Clear();
        foreach (object entity in _pending)
        {
            switch (entity)
            {
                case Position p:
                    Positions.Add(p);
                    _versions[p.Id] = ++_nextVersion;
                    break;
                case PositionChangeRecord r:
                    ChangeRecords.Add(r);
                    break;
                case CriterionChangeRecord r:
                    CriterionRecords.Add(r);
                    break;
                case CriteriaSuggestionRun r:
                    SuggestionRuns.Add(r);
                    break;
                case SuggestionDecision d:
                    // The table's key: a second decision on one suggestion fails, as PostgreSQL's would.
                    if (Decisions.Exists(x => x.SuggestionId == d.SuggestionId))
                    {
                        throw new InvalidOperationException("Duplicate key: criteria_suggestion_decisions.");
                    }

                    Decisions.Add(d);
                    break;
            }
        }

        _pending.Clear();
        Saves++;
        return Task.CompletedTask;
    }

    /// <summary>Seeds a saved position straight into the store.</summary>
    public Position Seed(Position position)
    {
        Positions.Add(position);
        _versions[position.Id] = ++_nextVersion;
        return position;
    }

    private static bool InScope(Position position, PositionScope scope) =>
        scope.OnlyHiringManagerUserId is not { } only || position.HiringManagerUserId == only;
}
