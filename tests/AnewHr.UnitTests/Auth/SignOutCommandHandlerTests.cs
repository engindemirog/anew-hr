using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Auth.Commands.ContinueSession;
using AnewHr.Application.Features.Auth.Commands.SignIn;
using AnewHr.Application.Features.Auth.Commands.SignOut;
using AnewHr.Domain.Identity;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.UnitTests.Auth;

/// <summary>Spec 0002, AC-7: signing out ends this device's session only.</summary>
public sealed class SignOutCommandHandlerTests
{
    private const string Password = "correct horse battery";
    private readonly InMemoryIdentityStore _store = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly FakeSessionTokenFactory _tokens = new();
    private readonly FakeTimeProvider _time = new();
    private readonly User _user;

    public SignOutCommandHandlerTests()
    {
        _user = new User(Guid.NewGuid(), Guid.NewGuid(), "Ada", "ada@acme.test", _hasher.Hash(Password), Role.Employee, _time.GetUtcNow()); // no second factor due (spec 0004)
        _store.Users.Add(_user);
    }

    private async Task<string> SignInAsync() =>
        (await new SignInCommandHandler(_store, _store, _store, _hasher, _tokens, new FakeAccessTokenIssuer(_time), _store, _time)
            .Handle(new SignInCommand("ada@acme.test", Password), TestContext.Current.CancellationToken)).SessionToken!;

    [Fact]
    public async Task Signing_out_ends_this_device_and_keeps_the_other()
    {
        string thisDevice = await SignInAsync();
        string otherDevice = await SignInAsync();
        Session thisSession = _store.Sessions[0];

        var currentUser = new FakeCurrentUser { UserId = _user.Id, TenantId = _user.TenantId, SessionId = thisSession.Id, Role = Role.Employee };
        await new SignOutCommandHandler(currentUser, _store, _store, _time).Handle(new SignOutCommand(), TestContext.Current.CancellationToken);

        var continueSession = new ContinueSessionCommandHandler(_store, _tokens, new FakeAccessTokenIssuer(_time), _store, _time);
        (await Should.ThrowAsync<AuthenticationFailedException>(() =>
            continueSession.Handle(new ContinueSessionCommand(thisDevice), TestContext.Current.CancellationToken)))
            .Code.ShouldBe(AuthenticationFailedException.SessionEnded);
        (await continueSession.Handle(new ContinueSessionCommand(otherDevice), TestContext.Current.CancellationToken))
            .SessionToken.ShouldNotBeNullOrEmpty();
    }
}
