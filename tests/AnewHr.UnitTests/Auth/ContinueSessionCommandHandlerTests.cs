using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Auth;
using AnewHr.Application.Features.Auth.Commands.ContinueSession;
using AnewHr.Application.Features.Auth.Commands.SignIn;
using AnewHr.Domain.Identity;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.UnitTests.Auth;

/// <summary>Spec 0002, AC-6 and AC-7: the session slides for 7 days and its token is single-use.</summary>
public sealed class ContinueSessionCommandHandlerTests
{
    private const string Password = "correct horse battery";
    private readonly InMemoryIdentityStore _store = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly FakeSessionTokenFactory _tokens = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));

    public ContinueSessionCommandHandlerTests() =>
        _store.Users.Add(new User(Guid.NewGuid(), Guid.NewGuid(), "Ada", "ada@acme.test", _hasher.Hash(Password), Role.Employee, _time.GetUtcNow())); // no second factor due (spec 0004)

    private async Task<string> SignInAsync() =>
        (await new SignInCommandHandler(_store, _store, _store, _hasher, _tokens, new FakeAccessTokenIssuer(_time), _store, _time)
            .Handle(new SignInCommand("ada@acme.test", Password), TestContext.Current.CancellationToken)).SessionToken!;

    private Task<SessionStartedResponse> Continue(string token) =>
        new ContinueSessionCommandHandler(_store, _tokens, new FakeAccessTokenIssuer(_time), _store, _time)
            .Handle(new ContinueSessionCommand(token), TestContext.Current.CancellationToken);

    private async Task ShouldBeEnded(string token) =>
        (await Should.ThrowAsync<AuthenticationFailedException>(() => Continue(token))).Code.ShouldBe(AuthenticationFailedException.SessionEnded);

    [Fact]
    public async Task Continuing_gives_a_new_token_and_a_new_access_token()
    {
        string first = await SignInAsync();
        _time.Advance(TimeSpan.FromMinutes(20)); // past the access token's 15 minutes

        SessionStartedResponse next = await Continue(first);

        next.SessionToken.ShouldNotBe(first);
        next.AccessToken.ExpiresAt.ShouldBe(_time.GetUtcNow() + TimeSpan.FromMinutes(15));
    }

    [Fact]
    public async Task Use_within_seven_days_keeps_the_session_alive()
    {
        string token = await SignInAsync();
        for (int day = 0; day < 3; day++)
        {
            _time.Advance(TimeSpan.FromDays(6));
            token = (await Continue(token)).SessionToken!;
        }
    }

    [Fact]
    public async Task Seven_days_without_use_end_the_session()
    {
        string token = await SignInAsync();
        _time.Advance(TimeSpan.FromDays(7));

        await ShouldBeEnded(token);
    }

    [Fact]
    public async Task A_used_token_cannot_be_reused_and_its_reuse_ends_the_session()
    {
        string first = await SignInAsync();
        string second = (await Continue(first)).SessionToken!;

        await ShouldBeEnded(first);
        await ShouldBeEnded(second); // the reuse ended the whole session
        _store.Sessions.ShouldHaveSingleItem().EndedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task Unknown_token_is_refused_as_ended()
    {
        await ShouldBeEnded("never-issued");
    }

    [Fact]
    public async Task Missing_token_is_refused_as_no_session()
    {
        (await Should.ThrowAsync<AuthenticationFailedException>(() => Continue(string.Empty)))
            .Code.ShouldBe(AuthenticationFailedException.SessionRequired);
    }
}
