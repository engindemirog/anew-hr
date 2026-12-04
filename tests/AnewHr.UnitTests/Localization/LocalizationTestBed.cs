using AnewHr.Application.Common.Localization;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Localization;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Time.Testing;

namespace AnewHr.UnitTests.Localization;

/// <summary>An organization with English (default) and Turkish, its Administrator signed in, and a small catalogue.</summary>
public sealed class LocalizationTestBed
{
    public static readonly DateTimeOffset Start = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    public LocalizationTestBed()
    {
        Store = InMemoryLanguageStore.WithBuiltIns(TenantId, Start);
        Administrator = new User(Guid.CreateVersion7(), TenantId, "Ada Admin", "ada@acme.test", "hash", Role.Admin, Start);
        Store.Users.Add(Administrator);
    }

    public Guid TenantId { get; } = Guid.CreateVersion7();

    public User Administrator { get; }

    public InMemoryLanguageStore Store { get; }

    public FakeTimeProvider Clock { get; } = new(Start);

    public ICurrentUser CurrentUser => new SignedIn(Administrator);

    public ITextCatalogue Catalogue { get; } = new FixedCatalogue(new Dictionary<string, string>
    {
        ["shell.title"] = "ANEW HR",
        ["status.version"] = "Version {{version}}",
        ["session.user"] = "{{name}} ({{role}})",
    });

    public Language Add(string tag, string name = "Deutsch")
    {
        var language = Language.Add(Guid.CreateVersion7(), TenantId, tag, name, Start);
        Store.Languages.Add(language);
        return language;
    }

    public Language Find(string tag) => Store.Languages.Single(l => l.Tag == tag);

    public CancellationToken Ct => TestContext.Current.CancellationToken;

    public sealed class FixedCatalogue(IReadOnlyDictionary<string, string> english) : ITextCatalogue
    {
        public IReadOnlyDictionary<string, string> English { get; } = english;
    }

    private sealed class SignedIn(User user) : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public Guid? UserId => user.Id;

        public Guid? TenantId => user.TenantId;

        public Guid? SessionId => null;

        public Role? Role => user.Role;
    }
}
