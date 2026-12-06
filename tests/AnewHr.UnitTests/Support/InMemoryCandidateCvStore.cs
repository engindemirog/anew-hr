using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;

namespace AnewHr.UnitTests.Support;

/// <summary>
/// An in-memory stand-in for spec 0015's CV ports of one organization: CVs and their records become visible on save, a
/// delete inside a transaction is undone by a rollback, and a second CV for one candidate fails the save as PostgreSQL's
/// unique key would. <see cref="Calls"/> shows the order of locks, deletes and saves.
/// </summary>
public sealed class InMemoryCandidateCvStore : ICandidateCvRepository, ICandidateCvLog, IUnitOfWork
{
    private readonly List<CandidateCv> _pendingCvs = [];
    private readonly List<CandidateCvRecord> _pendingRecords = [];
    private List<CandidateCv>? _beforeTransaction;

    public List<CandidateCv> Cvs { get; } = [];

    public List<CandidateCvRecord> Records { get; } = [];

    public List<string> Calls { get; } = [];

    /// <summary>Runs just before the next save, as another request committing first would.</summary>
    public Action? BeforeNextSave { get; set; }

    public void Add(CandidateCv cv) => _pendingCvs.Add(cv);

    public void Append(CandidateCvRecord record) => _pendingRecords.Add(record);

    public Task<StoredCvSummary?> SummaryAsync(Guid candidateId, CancellationToken cancellationToken) =>
        Task.FromResult(Cvs.Where(c => c.CandidateId == candidateId)
            .Select(c => new StoredCvSummary(c.Id, c.Format, c.SizeBytes, c.PageCount, c.TextState, c.Arrival, c.UploadedAt, c.UploadedByUserId))
            .SingleOrDefault());

    public Task<CandidateCv?> FindAsync(Guid candidateId, Guid cvId, CancellationToken cancellationToken) =>
        Task.FromResult(Cvs.SingleOrDefault(c => c.CandidateId == candidateId && c.Id == cvId));

    public Task<Guid?> LockCurrentAsync(Guid candidateId, CancellationToken cancellationToken)
    {
        Calls.Add($"lock:{candidateId}");
        return Task.FromResult(Cvs.SingleOrDefault(c => c.CandidateId == candidateId)?.Id);
    }

    public Task DeleteAsync(Guid cvId, CancellationToken cancellationToken)
    {
        Calls.Add($"delete:{cvId}");
        Cvs.RemoveAll(c => c.Id == cvId);
        return Task.CompletedTask;
    }

    public bool HasOpenTransaction => _beforeTransaction is not null;

    public bool HasPendingChanges => _pendingCvs.Count + _pendingRecords.Count > 0;

    public int Transactions { get; private set; }

    public async Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        Transactions++;
        _beforeTransaction = [.. Cvs];
        try
        {
            return await work(cancellationToken);
        }
        catch
        {
            Cvs.Clear();
            Cvs.AddRange(_beforeTransaction);
            _pendingCvs.Clear();
            _pendingRecords.Clear();
            throw;
        }
        finally
        {
            _beforeTransaction = null;
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        Action? before = BeforeNextSave;
        BeforeNextSave = null;
        before?.Invoke();
        if (_pendingCvs.Any(p => Cvs.Exists(c => c.TenantId == p.TenantId && c.CandidateId == p.CandidateId)))
        {
            _pendingCvs.Clear();
            _pendingRecords.Clear();
            throw new ConflictException(ConflictException.Concurrent);
        }

        Calls.Add("save");
        Cvs.AddRange(_pendingCvs);
        Records.AddRange(_pendingRecords);
        _pendingCvs.Clear();
        _pendingRecords.Clear();
        return Task.CompletedTask;
    }
}
