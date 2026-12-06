using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Applications;
using AnewHr.Application.Features.Candidates.Import;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;

namespace AnewHr.UnitTests.Support;

/// <summary>
/// An in-memory stand-in for the candidate and application ports of one organization (spec 0010). New rows
/// become visible on save, a saved change gives the candidate a new version, and a failed transaction gives
/// its numbers back and drops what was not saved, as with PostgreSQL. Positions come from <paramref name="positions"/>.
/// </summary>
public sealed class InMemoryCandidateStore(InMemoryPositionStore positions)
    : ICandidateRepository, ICandidateNumberAllocator, ICandidateChangeLog, IApplicationRepository, IApplicationChangeLog, IAuditLog, IUnitOfWork
{
    private readonly List<object> _pending = [];
    private readonly Dictionary<Guid, uint> _versions = [];
    private readonly Dictionary<Guid, uint> _loadedVersions = [];
    private uint _nextVersion = 500;

    public List<Candidate> Candidates { get; } = [];

    public List<JobApplication> Applications { get; } = [];

    public List<CandidateChangeRecord> CandidateRecords { get; } = [];

    public List<ApplicationChangeRecord> ApplicationRecords { get; } = [];

    /// <summary>What the store was asked, in order (<c>share-lock:</c>, <c>insert:</c>, <c>save</c>): the lock order of an add.</summary>
    public List<string> Calls { get; } = [];

    /// <summary>The last number given per organization.</summary>
    public Dictionary<Guid, int> Counters { get; } = [];

    public int Transactions { get; private set; }

    /// <summary>Set to make the next save find the row changed by someone else, as PostgreSQL's row-version check would.</summary>
    public bool ChangedOnNextSave { get; set; }

    /// <summary>Someone else saved a change to the candidate: it has a new version.</summary>
    public void ChangeElsewhere(Candidate candidate) => _versions[candidate.Id] = ++_nextVersion;

    public void Add(Candidate candidate) => _pending.Add(candidate);

    public Task<Candidate?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        Candidate? found = Candidates.Find(c => c.Id == id);
        if (found is not null)
        {
            _loadedVersions[found.Id] = _versions[found.Id];
        }

        return Task.FromResult(found);
    }

    public Task<IReadOnlyList<Candidate>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Candidate>>(Candidates.OrderByDescending(c => c.Number).Take(ICandidateRepository.ListLimit).ToList());

    public uint VersionOf(Candidate candidate) => _loadedVersions.TryGetValue(candidate.Id, out uint loaded) ? loaded : _versions[candidate.Id];

    public Task<bool> CreatedByImportAsync(Guid candidateId, CancellationToken cancellationToken) =>
        Task.FromResult(CandidateRecords.Exists(r => r.CandidateId == candidateId && r.Kind == CandidateChangeKind.Created && r.ImportEntryId is not null));

    public void Add(JobApplication application) => _pending.Add(application);

    public Task<int> CountForPositionAsync(Guid positionId, CancellationToken cancellationToken)
    {
        Calls.Add($"count:{positionId}");
        return Task.FromResult(Applications.Count(a => a.PositionId == positionId));
    }

    public Task<int> ReserveAsync(Guid tenantId, int count, CancellationToken cancellationToken)
    {
        Calls.Add($"reserve:{count}");
        int first = Counters.GetValueOrDefault(tenantId) + 1;
        Counters[tenantId] = first + count - 1;
        return Task.FromResult(first);
    }

    /// <summary>As the database: e-mail by the one key rule (<see cref="EmailKey"/>), phone by its digits, saved candidates only.</summary>
    public Task<(IReadOnlySet<string> EmailKeys, IReadOnlySet<string> PhoneDigits)> MatchContactsAsync(IReadOnlyCollection<string> emailKeys, IReadOnlyCollection<string> phoneDigits, CancellationToken cancellationToken)
    {
        Calls.Add("match");
        IReadOnlySet<string> emails = Candidates.Where(c => c.Email is not null).Select(c => EmailKey.Of(c.Email!)).Where(emailKeys.Contains).ToHashSet();
        IReadOnlySet<string> phones = Candidates.Where(c => c.Phone is not null).Select(c => string.Concat(c.Phone!.Where(char.IsAsciiDigit))).Where(phoneDigits.Contains).ToHashSet();
        return Task.FromResult((emails, phones));
    }

    /// <summary>The saved import entries with their counts (spec 0022).</summary>
    public List<(AuditLogEntry Entry, AuditImportDetail Detail)> Imports { get; } = [];

    /// <summary>Set to make the next save fail as a database error would (spec 0022, AC-5: nothing is left).</summary>
    public Exception? FailOnNextSave { get; set; }

    public void Append(AuditLogEntry entry, AuditRationale? rationale) => throw new InvalidOperationException("The candidate store records imports only.");

    public void Append(AuditLogEntry entry, AuditEngineDetail detail) => throw new InvalidOperationException("The candidate store records imports only.");

    public void Append(AuditLogEntry entry, AuditExportDetail detail) => throw new InvalidOperationException("The candidate store records imports only.");

    /// <summary>As the database-backed log: import details belong to their own import entry (spec 0022).</summary>
    public void Append(AuditLogEntry entry, AuditImportDetail detail)
    {
        if (!entry.Action.IsImport() || detail.AuditEntryId != entry.Id)
        {
            throw new ArgumentException("Import details belong to their own import entry.", nameof(detail));
        }

        Calls.Add("append-import");
        _pending.Add((entry, detail));
    }

    public Task<int> NextAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        int next = Counters.GetValueOrDefault(tenantId) + 1;
        Counters[tenantId] = next;
        return Task.FromResult(next);
    }

    public void Append(CandidateChangeRecord record) => _pending.Add(record);

    public void Append(ApplicationChangeRecord record) => _pending.Add(record);

    public Task<PositionStatus?> ShareLockPositionAsync(Guid positionId, CancellationToken cancellationToken)
    {
        Calls.Add($"share-lock:{positionId}");
        return Task.FromResult(positions.Positions.Find(p => p.Id == positionId)?.Status);
    }

    public Task<bool> AddIfAbsentAsync(JobApplication application, CancellationToken cancellationToken)
    {
        Calls.Add($"insert:{application.PositionId}");
        if (Applications.Exists(a => a.TenantId == application.TenantId && a.CandidateId == application.CandidateId && a.PositionId == application.PositionId)
            || _pending.OfType<JobApplication>().Any(a => a.CandidateId == application.CandidateId && a.PositionId == application.PositionId))
        {
            return Task.FromResult(false);
        }

        _pending.Add(application);
        return Task.FromResult(true);
    }

    public Task<IReadOnlyList<MaskedApplicationView>> ListMaskedForPositionAsync(Guid positionId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MaskedApplicationView>>(
            Applications.Where(a => a.PositionId == positionId)
                .OrderByDescending(a => a.AppliedAt).ThenByDescending(a => a.Id)
                .Select(a => new MaskedApplicationView(a.Id, Candidates.Single(c => c.Id == a.CandidateId).BusinessId, a.Stage, a.Masked, a.AppliedAt))
                .ToList());

    public Task<IReadOnlyList<CandidateApplication>> ListForCandidateAsync(Guid candidateId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CandidateApplication>>(
            Applications.Where(a => a.CandidateId == candidateId)
                .OrderByDescending(a => a.AppliedAt).ThenByDescending(a => a.Id)
                .Select(a =>
                {
                    Position position = positions.Positions.Single(p => p.Id == a.PositionId);
                    return new CandidateApplication(a.Id, a.PositionId, position.BusinessId, position.Title, a.Stage, a.AppliedAt);
                })
                .ToList());

    // Never handed to the engine gateway: only its own store reads these (spec 0014, B-85 guard).
    public bool HasOpenTransaction => false;

    public bool HasPendingChanges => false;

    public async Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        Transactions++;
        var counters = new Dictionary<Guid, int>(Counters);
        try
        {
            return await work(cancellationToken);
        }
        catch
        {
            // A rollback gives the numbers back (AC-2) and drops what was not saved.
            Counters.Clear();
            foreach (KeyValuePair<Guid, int> counter in counters)
            {
                Counters[counter.Key] = counter.Value;
            }

            _pending.Clear();
            throw;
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

        if (FailOnNextSave is { } failure)
        {
            FailOnNextSave = null;
            _pending.Clear();
            throw failure;
        }

        Calls.Add("save");
        foreach (Guid loaded in _loadedVersions.Keys)
        {
            // A loaded candidate whose consent changed gets a new version; an unchanged one keeps it (EF saves only modified rows).
            Candidate? candidate = Candidates.Find(c => c.Id == loaded);
            if (candidate is not null && _pending.OfType<CandidateChangeRecord>().Any(r => r.CandidateId == loaded && r.Kind == CandidateChangeKind.ConsentRecorded))
            {
                _versions[loaded] = ++_nextVersion;
            }
        }

        _loadedVersions.Clear();
        foreach (object entity in _pending)
        {
            switch (entity)
            {
                case Candidate c:
                    Candidates.Add(c);
                    _versions[c.Id] = ++_nextVersion;
                    break;
                case JobApplication a:
                    Applications.Add(a);
                    break;
                case CandidateChangeRecord r:
                    CandidateRecords.Add(r);
                    break;
                case ApplicationChangeRecord r:
                    ApplicationRecords.Add(r);
                    break;
                case ValueTuple<AuditLogEntry, AuditImportDetail> import:
                    Imports.Add(import);
                    break;
            }
        }

        _pending.Clear();
        return Task.CompletedTask;
    }

    /// <summary>Seeds a saved candidate straight into the store.</summary>
    public Candidate Seed(Candidate candidate)
    {
        Candidates.Add(candidate);
        _versions[candidate.Id] = ++_nextVersion;
        Counters[candidate.TenantId] = Math.Max(Counters.GetValueOrDefault(candidate.TenantId), candidate.Number);
        return candidate;
    }
}
