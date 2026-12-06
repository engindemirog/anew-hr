using System.Reflection;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;

namespace AnewHr.UnitTests.Support;

/// <summary>
/// An in-memory stand-in for the pipeline's ports of one organization (spec 0011): the audit log, the pipeline's
/// reads and the unit of work. It reads applications, candidates and positions from the spec 0010 stores. An
/// entry is visible only once saved; a saved change gives the application a new version; a failed transaction
/// puts a loaded application back as it was and drops what was not saved, as PostgreSQL's rollback would.
/// </summary>
public sealed class InMemoryAuditLog(InMemoryCandidateStore candidates, InMemoryPositionStore positions) : IAuditLog, IPipelineRepository, IUnitOfWork
{
    private static readonly PropertyInfo[] Tracked =
        [.. new[] { nameof(JobApplication.Stage), nameof(JobApplication.StageChangedAt), nameof(JobApplication.ArchivedAt), nameof(JobApplication.ArchiveReason) }
            .Select(n => typeof(JobApplication).GetProperty(n)!)];

    private readonly List<(AuditLogEntry Entry, AuditRationale? Rationale)> _pending = [];
    private readonly List<(AuditLogEntry Entry, AuditExportDetail Detail)> _pendingExports = [];
    private readonly Dictionary<Guid, uint> _versions = [];
    private readonly Dictionary<Guid, object?[]> _loaded = [];
    private uint _nextVersion = 900;

    /// <summary>The saved entries, in the order written, with their rationales (spec 0020: none for a forward move without a note).</summary>
    public List<(AuditLogEntry Entry, AuditRationale? Rationale)> Entries { get; } = [];

    /// <summary>What the store was asked, in order (<c>lock:</c>, <c>find:</c>, <c>save</c>): the lock order of a decision.</summary>
    public List<string> Calls { get; } = [];

    /// <summary>The saved export entries with their counts (spec 0021), in the order written.</summary>
    public List<(AuditLogEntry Entry, AuditExportDetail Detail)> Exports { get; } = [];

    /// <summary>Set to make the next save fail as a database error would (spec 0021, AC-5: no entry, no file).</summary>
    public Exception? FailOnNextSave { get; set; }

    public int Transactions { get; private set; }

    /// <summary>Set to make the next save find the row changed by someone else, as PostgreSQL's <c>xmin</c> check would.</summary>
    public bool ChangedOnNextSave { get; set; }

    /// <summary>Someone else saved a change to the application: it has a new version.</summary>
    public void ChangeElsewhere(JobApplication application) => _versions[application.Id] = ++_nextVersion;

    /// <summary>As the database-backed log: a decision without a move reason needs its rationale (spec 0020, plan amendment A-2).</summary>
    public void Append(AuditLogEntry entry, AuditRationale? rationale)
    {
        if (!entry.Action.IsApplicationDecision() || (rationale is not null && rationale.AuditEntryId != entry.Id) || (rationale is null && entry.MoveReason is null))
        {
            throw new ArgumentException("A rationale belongs to its own decision; only a forward move with its reason may come without one.", nameof(rationale));
        }

        _pending.Add((entry, rationale));
    }

    /// <summary>The pipeline appends no engine entry (spec 0013): its store refuses one, so a test would see it.</summary>
    public void Append(AuditLogEntry entry, AuditEngineDetail detail) =>
        throw new InvalidOperationException("The pipeline's write path appends no engine entry.");

    /// <summary>As the database-backed log: export details belong to their own export entry (spec 0021).</summary>
    public void Append(AuditLogEntry entry, AuditExportDetail detail)
    {
        if (!entry.Action.IsExport() || detail.AuditEntryId != entry.Id)
        {
            throw new ArgumentException("Export details belong to their own export entry.", nameof(detail));
        }

        Calls.Add("append-export");
        _pendingExports.Add((entry, detail));
    }

    /// <summary>The pipeline appends no import entry (spec 0022): the candidate store records imports, so a test would see it here.</summary>
    public void Append(AuditLogEntry entry, AuditImportDetail detail) =>
        throw new InvalidOperationException("The pipeline appends no import entry.");

    public Task LockAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        Calls.Add($"lock:{applicationId}");
        return Task.CompletedTask;
    }

    /// <summary>Records the ids in the order the statement would lock them.</summary>
    public Task LockManyAsync(IReadOnlyCollection<Guid> applicationIds, CancellationToken cancellationToken)
    {
        Calls.Add($"lock-many:{string.Join(',', applicationIds)}");
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<PipelineApplication>> FindManyAsync(IReadOnlyCollection<Guid> applicationIds, PositionScope scope, CancellationToken cancellationToken)
    {
        List<PipelineApplication> found = [];
        foreach (Guid id in applicationIds)
        {
            if (await FindAsync(id, scope, cancellationToken) is { } application)
            {
                found.Add(application);
            }
        }

        return found;
    }

    public Task<PipelineApplication?> FindAsync(Guid applicationId, PositionScope scope, CancellationToken cancellationToken)
    {
        Calls.Add($"find:{applicationId}");
        JobApplication? application = candidates.Applications.Find(a => a.Id == applicationId);
        Position? position = application is null ? null : positions.Positions.Find(p => p.Id == application.PositionId);
        if (application is null || position is null || (scope.OnlyHiringManagerUserId is { } only && position.HiringManagerUserId != only))
        {
            return Task.FromResult<PipelineApplication?>(null);
        }

        _loaded[application.Id] = [.. Tracked.Select(p => p.GetValue(application))];
        Candidate candidate = candidates.Candidates.Single(c => c.Id == application.CandidateId);
        return Task.FromResult<PipelineApplication?>(new PipelineApplication(application, candidate.BusinessId, candidate.RetentionEndsOn, position.BusinessId, position.Title));
    }

    public uint VersionOf(JobApplication application) => _versions.TryGetValue(application.Id, out uint version) ? version : _versions[application.Id] = ++_nextVersion;

    public Task<IReadOnlyList<PipelineCardView>> ListForPositionAsync(Guid positionId, DateOnly today, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PipelineCardView>>(
            candidates.Applications.Where(a => a.PositionId == positionId)
                .OrderBy(a => a.AppliedAt).ThenBy(a => a.Id)
                .Take(IPipelineRepository.PipelineLimit)
                .Select(a => new PipelineCardView(
                    a.Id, candidates.Candidates.Single(c => c.Id == a.CandidateId).BusinessId, a.Stage, a.Masked, a.AppliedAt, a.InStageSince, a.IsArchived, a.ArchivedAt, a.ArchiveReason,
                    VersionOf(a), candidates.Candidates.Single(c => c.Id == a.CandidateId).RetentionEndsOn < today))
                .ToList());

    public Task<IReadOnlyList<StoredHistoryLine>> ListHistoryAsync(Guid applicationId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StoredHistoryLine>>(
        [
            .. candidates.ApplicationRecords.Where(r => r.ApplicationId == applicationId).OrderBy(r => r.At)
                .Select(r => new StoredHistoryLine(r.At, r.ActorUserId, ApplicationHistoryAction.Added, null, r.NewStage, null, null)),
            .. Entries.Where(e => e.Entry.ApplicationId == applicationId)
                .Select(e => new StoredHistoryLine(
                    e.Entry.At, e.Entry.ActorUserId, ActionOf(e.Entry.Action), e.Entry.FromStage, e.Entry.ToStage!.Value, e.Entry.ArchiveReason, e.Rationale?.Text, e.Entry.MoveReason,
                    e.Entry.BulkMoveId is { } bulk ? Entries.Count(x => x.Entry.BulkMoveId == bulk) : null)),
        ]);

    /// <summary>Spec 0015: the CV evidence state of each candidate, as a test sets it; none by default.</summary>
    public Dictionary<Guid, (CvEvidenceState State, DateTimeOffset? UploadedAt)> Evidence { get; } = [];

    public Task<(CvEvidenceState State, DateTimeOffset? UploadedAt)> EvidenceAsync(Guid candidateId, CancellationToken cancellationToken) =>
        Task.FromResult(Evidence.TryGetValue(candidateId, out var evidence) ? evidence : (CvEvidenceState.None, (DateTimeOffset?)null));

    // Never handed to the engine gateway: only its own store reads these (spec 0014, B-85 guard).
    public bool HasOpenTransaction => false;

    public bool HasPendingChanges => false;

    public async Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        Transactions++;
        try
        {
            return await work(cancellationToken);
        }
        catch
        {
            // A rollback: loaded applications are as they were, unsaved entries are gone.
            foreach ((Guid id, object?[] values) in _loaded)
            {
                JobApplication application = candidates.Applications.Single(a => a.Id == id);
                for (int i = 0; i < Tracked.Length; i++)
                {
                    Tracked[i].SetValue(application, values[i]);
                }
            }

            _loaded.Clear();
            _pending.Clear();
            _pendingExports.Clear();
            throw;
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        if (ChangedOnNextSave)
        {
            ChangedOnNextSave = false;
            throw new ConflictException(ConflictException.Concurrent);
        }

        if (FailOnNextSave is { } failure)
        {
            FailOnNextSave = null;
            _pending.Clear();
            _pendingExports.Clear();
            throw failure;
        }

        Calls.Add("save");
        foreach ((AuditLogEntry entry, AuditRationale? _) in _pending)
        {
            _versions[entry.ApplicationId!.Value] = ++_nextVersion;
        }

        Entries.AddRange(_pending);
        _pending.Clear();
        Exports.AddRange(_pendingExports);
        _pendingExports.Clear();
        _loaded.Clear();
        return Task.CompletedTask;
    }

    private static ApplicationHistoryAction ActionOf(AuditAction action) => action switch
    {
        AuditAction.ApplicationMoved => ApplicationHistoryAction.Moved,
        AuditAction.ApplicationArchived => ApplicationHistoryAction.Archived,
        _ => ApplicationHistoryAction.Restored,
    };
}
