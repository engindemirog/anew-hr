using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Users;
using AnewHr.Domain.Identity;
using AnewHr.Infrastructure.Security;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Time.Testing;

namespace AnewHr.UnitTests.Users;

/// <summary>An organization with its signed-in Administrator, for the spec 0005 handlers.</summary>
public sealed class UserManagementTestBed
{
    public static readonly DateTimeOffset Start = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    public UserManagementTestBed()
    {
        Administrator = new User(Guid.NewGuid(), TenantId, "Ada Admin", "ada@acme.test", Hasher.Hash("ada's password!"), Role.Admin, Start);
        Store.Users.Add(Administrator);
        Actor = new SignedIn(Administrator);
    }

    public Guid TenantId { get; } = Guid.NewGuid();

    public InMemoryIdentityStore Store { get; } = new();

    public FakePasswordHasher Hasher { get; } = new();

    public FakeTimeProvider Time { get; } = new(Start);

    public SetupLinkTokenFactory Tokens { get; } = new();

    public User Administrator { get; }

    public SignedIn Actor { get; set; }

    public UserAdministration Administration => new(Actor, Store, Store);

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public User Add(string name, Role role = Role.Employee, UserStatus status = UserStatus.Active)
    {
        string email = $"{name.ToLowerInvariant()}@acme.test";
        User user = status == UserStatus.Invited
            ? User.Invite(Guid.NewGuid(), TenantId, name, email, role, Start)
            : new User(Guid.NewGuid(), TenantId, name, email, Hasher.Hash(name + " password!"), role, Start);
        if (status == UserStatus.Deactivated)
        {
            user.Deactivate();
        }

        Store.Users.Add(user);
        return user;
    }

    public Session SessionOf(User user)
    {
        var session = new Session(Guid.NewGuid(), user.TenantId, user.Id, $"hash-{Guid.NewGuid():N}", Start);
        Store.Sessions.Add(session);
        return session;
    }

    public sealed class SignedIn(User user) : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public Guid? UserId => user.Id;

        public Guid? TenantId => user.TenantId;

        public Guid? SessionId => null;

        public Role? Role => user.Role;
    }
}
