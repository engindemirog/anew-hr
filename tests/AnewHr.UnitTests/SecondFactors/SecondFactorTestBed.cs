using System.Security.Cryptography;
using AnewHr.Domain.Identity;
using AnewHr.Infrastructure.Security;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace AnewHr.UnitTests.SecondFactors;

/// <summary>A login with the real TOTP, secret protector and recovery-code hashing, over the in-memory store.</summary>
public sealed class SecondFactorTestBed
{
    public const string Password = "correct horse battery";

    public SecondFactorTestBed(Role role = Role.Employee)
    {
        User = new User(Guid.NewGuid(), Guid.NewGuid(), "Ada Lovelace", "ada@acme.test", Hasher.Hash(Password), role, Time.GetUtcNow());
        Store.Users.Add(User);
        Settings = AuthSettings.From(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [AuthSettings.SigningKeyKey] = new string('s', AuthSettings.MinimumKeyBytes),
                [AuthSettings.SecretKeyKey] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(AuthSettings.SecretKeyBytes)),
            })
            .Build());
        Protector = new AesGcmSecretProtector(Settings);
        RecoveryCodes = new RecoveryCodeFactory(Settings);
    }

    public AuthSettings Settings { get; }

    public InMemoryIdentityStore Store { get; } = new();

    public FakePasswordHasher Hasher { get; } = new();

    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));

    public Rfc6238Totp Totp { get; } = new();

    public RecoveryCodeFactory RecoveryCodes { get; }

    public FakeSessionTokenFactory SessionTokens { get; } = new();

    public AesGcmSecretProtector Protector { get; }

    public User User { get; }

    public byte[] Secret { get; } = RandomNumberGenerator.GetBytes(20);

    public string CurrentCode => Rfc6238Totp.CodeAt(Secret, Rfc6238Totp.StepAt(Time.GetUtcNow()));

    /// <summary>Stores the second factor as switched on, with these recovery codes, as enrolment leaves it.</summary>
    public void SwitchOn(params string[] recoveryCodes)
    {
        var factor = new SecondFactor(User.Id, User.TenantId, Protector.Protect(Secret, User.Id), Time.GetUtcNow());
        factor.TryEnable(Rfc6238Totp.StepAt(Time.GetUtcNow()) - 10, Time.GetUtcNow());
        Store.SecondFactors.Add(factor);
        Store.RecoveryCodes.AddRange(recoveryCodes.Select(c => new RecoveryCode(Guid.NewGuid(), User.TenantId, User.Id, RecoveryCodes.HashOf(User.Id, c))));
    }

    /// <summary>A session at this stage, and the signed-in person it belongs to.</summary>
    public FakeCurrentUser StartSession(SessionStage stage)
    {
        var session = new Session(Guid.NewGuid(), User.TenantId, User.Id, "hash:pending-" + Guid.NewGuid(), Time.GetUtcNow(), stage);
        Store.Sessions.Add(session);
        return new FakeCurrentUser { UserId = User.Id, TenantId = User.TenantId, SessionId = session.Id, Role = User.Role };
    }

    public Session SessionOf(FakeCurrentUser user) => Store.Sessions.Single(s => s.Id == user.SessionId);
}
