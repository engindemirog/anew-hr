using System.Security.Cryptography;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Services;
using AnewHr.Application.Features.EngineProviders;
using AnewHr.Domain.Engine;
using AnewHr.Domain.Identity;
using AnewHr.Infrastructure.Security;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace AnewHr.UnitTests.Engine;

/// <summary>
/// Two organizations' Administrators, the fake provider, the real key protector under a random installation key, and
/// an in-memory store (spec 0013). Test keys are plainly fake (<c>test-key-…</c>), never shaped like a real provider
/// key, so the secrets scan never mistakes one (plan 0013, Risks, gitleaks).
/// </summary>
public sealed class EngineTestBed
{
    public const string KeyA = "test-key-organization-a-0000-7Qx2"; // gitleaks:allow fake provider key fixture, not a credential
    public const string KeyB = "test-key-organization-b-1111-9zZ1"; // gitleaks:allow fake provider key fixture, not a credential

    public EngineTestBed()
    {
        AdminA = FakeCurrentUser.As(Role.Admin);
        AdminB = FakeCurrentUser.As(Role.Admin);
        Store = new InMemoryEngineStore(AdminA);
        Protector = new AesGcmProviderKeyProtector(AuthSettings.From(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [AuthSettings.SigningKeyKey] = new string('s', AuthSettings.MinimumKeyBytes),
                [AuthSettings.SecretKeyKey] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(AuthSettings.SecretKeyBytes)),
            })
            .Build()));
    }

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero));

    public FakeCurrentUser AdminA { get; }

    public FakeCurrentUser AdminB { get; }

    public FakeCurrentUser Actor
    {
        get => (FakeCurrentUser)Store.CurrentUser;
        set => Store.CurrentUser = value;
    }

    public InMemoryEngineStore Store { get; }

    public FakeEngineProvider Provider { get; } = new();

    public AesGcmProviderKeyProtector Protector { get; }

    public IProductVersionProvider ProductVersion { get; } = new FixedVersion("1.4.0+0123abc");

    public EngineGateway Gateway => new(Actor, Store, Protector, [Provider], Store, Store, ProductVersion, Time, NullLogger<EngineGateway>.Instance);

    public EngineProviderManagement Management => new(Actor, Store, Protector, Store, Store, Time, NullLogger<EngineProviderManagement>.Instance);

    /// <summary>A set-up stored for <paramref name="admin"/>'s organization with <paramref name="key"/>, as saved earlier.</summary>
    public EngineProviderSetup Seed(FakeCurrentUser admin, string key = KeyA, string model = EngineModelCatalogue.ClaudeOpus55)
    {
        var apiKey = ProviderApiKey.FromEntered(key);
        Guid tenant = admin.TenantId!.Value;
        return Store.Seed(EngineProviderSetup.Create(tenant, EngineProvider.Anthropic, model, Protector.Protect(apiKey, tenant), apiKey.LastFour, Time.GetUtcNow(), admin.UserId!.Value));
    }

    private sealed class FixedVersion(string version) : IProductVersionProvider
    {
        public string Version { get; } = version;
    }
}
