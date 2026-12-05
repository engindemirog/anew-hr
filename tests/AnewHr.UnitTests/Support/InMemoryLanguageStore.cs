using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Localization;

namespace AnewHr.UnitTests.Support;

/// <summary>
/// An in-memory stand-in for the language ports of spec 0006. <see cref="Steps"/> records the locks,
/// saves and user moves in order, so a test can check the lock order (docs/conventions.md, Known traps).
/// </summary>
public sealed class InMemoryLanguageStore : ILanguageRepository, ITranslationRepository, IUnitOfWork
{
    public List<Language> Languages { get; } = [];

    public List<Translation> Translations { get; } = [];

    /// <summary>The people of the organization, for moving them to the default (AC-8).</summary>
    public List<User> Users { get; } = [];

    public List<string> Steps { get; } = [];

    public bool InTransaction { get; private set; }

    public static InMemoryLanguageStore WithBuiltIns(Guid tenantId, DateTimeOffset now)
    {
        var store = new InMemoryLanguageStore();
        store.Languages.AddRange(Language.BuiltIns(tenantId, now));
        return store;
    }

    public Task LockOrganizationAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        if (!InTransaction)
        {
            throw new InvalidOperationException("The organization lock only holds inside a transaction.");
        }

        Steps.Add($"lock organization {tenantId}");
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Language>> ListActiveAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Language>>(Languages.Where(l => l.IsActive).OrderByDescending(l => l.IsBuiltIn).ThenBy(l => l.Tag, StringComparer.Ordinal).ToList());

    public Task<Language?> FindAsync(string tag, CancellationToken cancellationToken) => Task.FromResult(Languages.Find(l => l.Tag == tag));

    public Task<Language?> FindDefaultAsync(CancellationToken cancellationToken) => Task.FromResult(Languages.Find(l => l.IsDefault && l.IsActive));

    public Task<bool> HoldActiveAsync(Guid tenantId, string tag, CancellationToken cancellationToken)
    {
        if (!InTransaction)
        {
            throw new InvalidOperationException("The language lock only holds inside a transaction.");
        }

        Steps.Add($"hold {tag}");
        return Task.FromResult(Languages.Exists(l => l.Tag == tag && l.IsActive));
    }

    public void Add(Language language) => Languages.Add(language);

    public Task<int> MoveUsersToDefaultAsync(string tag, CancellationToken cancellationToken)
    {
        Steps.Add($"move users of {tag}");
        List<User> moved = Users.FindAll(u => u.PreferredLanguage == tag);
        moved.ForEach(u => typeof(User).GetProperty(nameof(User.PreferredLanguage))!.SetValue(u, null));
        return Task.FromResult(moved.Count);
    }

    public Task<IReadOnlyDictionary<string, string>> TextsAsync(string tag, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(Translations.Where(t => t.LanguageTag == tag).ToDictionary(t => t.Key, t => t.Text));

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> KeysByLanguageAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>>(
            Translations.GroupBy(t => t.LanguageTag).ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(t => t.Key).ToList()));

    Task<Translation?> ITranslationRepository.FindAsync(string tag, string key, CancellationToken cancellationToken) =>
        Task.FromResult(Translations.Find(t => t.LanguageTag == tag && t.Key == key));

    public void Add(Translation translation) => Translations.Add(translation);

    public void Remove(Translation translation) => Translations.Remove(translation);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        Steps.Add("save");
        return Task.CompletedTask;
    }

    // Never handed to the engine gateway: only its own store reads these (spec 0014, B-85 guard).
    public bool HasOpenTransaction => false;

    public bool HasPendingChanges => false;

    public async Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        InTransaction = true;
        try
        {
            return await work(cancellationToken);
        }
        finally
        {
            InTransaction = false;
        }
    }
}
