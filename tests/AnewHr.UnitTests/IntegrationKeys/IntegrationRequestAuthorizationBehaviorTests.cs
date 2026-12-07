using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using AnewHr.Infrastructure.Security;
using Microsoft.Extensions.Time.Testing;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using Shouldly;

namespace AnewHr.UnitTests.IntegrationKeys;

/// <summary>
/// Spec 0023, AC-5, AC-8, AC-9: every key failure is one 401 code; the order is 401 → 429 → 403; the presented secret is
/// hashed exactly once on every path; only a verified key sets the caller.
/// </summary>
public sealed class IntegrationRequestAuthorizationBehaviorTests
{
    public sealed record PositionsRequest : IRequest<string>, IIntegrationRequest
    {
        public IntegrationPermission Permission => IntegrationPermission.ReadPositions;
    }

    public sealed record ApplicationsRequest : IRequest<string>, IIntegrationRequest
    {
        public IntegrationPermission Permission => IntegrationPermission.ReadApplications;
    }

    public sealed record StaffRequest : IRequest<string>, ISecuredRequest
    {
        public string[] Roles => [Application.Common.Security.Roles.Admin];
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly CountingHasher _hasher = new();
    private readonly Directory _directory = new();
    private readonly IntegrationRateLimiter _limiter = new();
    private readonly Guid _tenant = Guid.CreateVersion7();

    private sealed class CountingHasher : IIntegrationKeyHasher
    {
        private readonly Sha256IntegrationKeyHasher _inner = new();

        public int Comparisons { get; private set; }

        public ReadOnlySpan<byte> DummyHash => _inner.DummyHash;

        public byte[] Hash(ReadOnlySpan<byte> secret) => _inner.Hash(secret);

        public bool Matches(ReadOnlySpan<byte> storedHash, ReadOnlySpan<byte> secret)
        {
            Comparisons++;
            return _inner.Matches(storedHash, secret);
        }
    }

    private sealed class Directory : IIntegrationKeyDirectory
    {
        public Dictionary<string, StoredIntegrationKey> Keys { get; } = [];

        public int Lookups { get; private set; }

        public Task<StoredIntegrationKey?> FindAsync(string publicId, CancellationToken cancellationToken)
        {
            Lookups++;
            return Task.FromResult(Keys.GetValueOrDefault(publicId));
        }
    }

    private sealed class Presenting(IntegrationKeyText? key) : IIntegrationCredential
    {
        public int Reads { get; private set; }

        public IntegrationKeyText? Presented
        {
            get
            {
                Reads++;
                return key;
            }
        }
    }

    private IntegrationKeyText Stored(bool positions = true, bool applications = true, DateTimeOffset? expiresAt = null, DateTimeOffset? revokedAt = null)
    {
        IntegrationKeyText key = IntegrationKeyText.Generate();
        _directory.Keys[key.PublicId] = new StoredIntegrationKey(Guid.CreateVersion7(), _tenant, _hasher.Hash(key.Secret), positions, applications, expiresAt ?? Now.AddDays(90), revokedAt);
        return key;
    }

    private async Task<(bool Reached, Exception? Error, IntegrationCaller Caller)> SendAsync<TRequest>(TRequest request, IntegrationKeyText? presented, ICurrentUser? signedIn = null)
        where TRequest : IRequest<string>
    {
        bool reached = false;
        var caller = new IntegrationCaller();
        var behavior = new IntegrationRequestAuthorizationBehavior<TRequest, string>(new Presenting(presented), _directory, _hasher, _limiter, caller, signedIn ?? new NobodyUser(), _clock);
        try
        {
            await behavior.Handle(request, _ => { reached = true; return Task.FromResult("handled"); }, TestContext.Current.CancellationToken);
            return (reached, null, caller);
        }
        catch (Exception e)
        {
            return (reached, e, caller);
        }
    }

    private static void ShouldBeKeyInvalid((bool Reached, Exception? Error, IntegrationCaller Caller) result, string because)
    {
        result.Reached.ShouldBeFalse(because);
        result.Error.ShouldBeOfType<AuthenticationFailedException>(because).Code.ShouldBe("integration.key-invalid", because);
        result.Error!.Message.ShouldBe("integration.key-invalid", because);
        result.Caller.KeyId.ShouldBeNull(because);
        result.Caller.TenantId.ShouldBeNull(because);
    }

    [Fact]
    public async Task AC5_an_active_key_with_the_permission_reaches_the_handler_and_sets_the_caller_to_its_organization()
    {
        IntegrationKeyText key = Stored();

        (bool reached, Exception? error, IntegrationCaller caller) = await SendAsync(new PositionsRequest(), key);

        error.ShouldBeNull();
        reached.ShouldBeTrue();
        caller.KeyId.ShouldBe(_directory.Keys[key.PublicId].KeyId);
        caller.TenantId.ShouldBe(_tenant);
    }

    [Fact]
    public async Task AC5_every_key_failure_is_the_same_refusal()
    {
        IntegrationKeyText known = Stored();
        IntegrationKeyText wrongSecret = IntegrationKeyText.TryParse(known.Reveal()[..18] + IntegrationKeyText.Generate().Reveal()[18..], out IntegrationKeyText? w) ? w! : throw new InvalidOperationException();
        IntegrationKeyText revoked = Stored(revokedAt: Now.AddMinutes(-1));
        IntegrationKeyText expired = Stored(expiresAt: Now.AddDays(-1));

        ShouldBeKeyInvalid(await SendAsync(new PositionsRequest(), null), "no key or a malformed one");
        ShouldBeKeyInvalid(await SendAsync(new PositionsRequest(), IntegrationKeyText.Generate()), "an unknown public identifier");
        ShouldBeKeyInvalid(await SendAsync(new PositionsRequest(), wrongSecret), "a known public identifier with a wrong secret");
        ShouldBeKeyInvalid(await SendAsync(new PositionsRequest(), revoked), "a revoked key");
        ShouldBeKeyInvalid(await SendAsync(new PositionsRequest(), expired), "an expired key");
    }

    [Fact]
    public async Task AC2_a_key_is_refused_from_its_expiry_time_on_and_answered_one_second_before()
    {
        IntegrationKeyText key = Stored(expiresAt: Now.AddSeconds(1));

        (await SendAsync(new PositionsRequest(), key)).Reached.ShouldBeTrue("one second before expiry");
        _clock.Advance(TimeSpan.FromSeconds(1));
        ShouldBeKeyInvalid(await SendAsync(new PositionsRequest(), key), "at the expiry time");
    }

    [Fact]
    public async Task AC9_the_presented_secret_is_hashed_and_compared_exactly_once_on_every_path()
    {
        IntegrationKeyText known = Stored();
        IntegrationKeyText revoked = Stored(revokedAt: Now);

        foreach ((string name, IntegrationKeyText? presented) in new (string, IntegrationKeyText?)[]
        {
            ("nothing presented", null),
            ("unknown identifier", IntegrationKeyText.Generate()),
            ("known and right", known),
            ("revoked", revoked),
        })
        {
            int before = _hasher.Comparisons;
            await SendAsync(new PositionsRequest(), presented);
            (_hasher.Comparisons - before).ShouldBe(1, name);
        }
    }

    [Fact]
    public async Task AC5_a_key_without_the_call_s_permission_is_not_permitted_and_sets_no_caller()
    {
        IntegrationKeyText positionsOnly = Stored(applications: false);
        IntegrationKeyText applicationsOnly = Stored(positions: false);

        (bool reached, Exception? error, IntegrationCaller caller) = await SendAsync(new ApplicationsRequest(), positionsOnly);
        reached.ShouldBeFalse();
        error.ShouldBeOfType<AccessDeniedException>();
        caller.KeyId.ShouldBeNull();

        (await SendAsync(new PositionsRequest(), applicationsOnly)).Error.ShouldBeOfType<AccessDeniedException>();
        (await SendAsync(new ApplicationsRequest(), applicationsOnly)).Reached.ShouldBeTrue();
    }

    [Fact]
    public async Task AC8_the_order_is_key_then_limit_then_permission()
    {
        IntegrationKeyText positionsOnly = Stored(applications: false);
        for (int i = 0; i < 60; i++)
        {
            (await SendAsync(new ApplicationsRequest(), positionsOnly)).Error.ShouldBeOfType<AccessDeniedException>("a call without the permission still counts");
        }

        RateLimitedException limited = (await SendAsync(new ApplicationsRequest(), positionsOnly)).Error.ShouldBeOfType<RateLimitedException>();
        limited.RetryAfter.ShouldBe(TimeSpan.FromSeconds(60));
        (await SendAsync(new PositionsRequest(), positionsOnly)).Error.ShouldBeOfType<RateLimitedException>();

        // A wrong secret for the same identifier is a 401 before any limit: the limit is the verified key's.
        IntegrationKeyText wrong = IntegrationKeyText.TryParse(positionsOnly.Reveal()[..18] + IntegrationKeyText.Generate().Reveal()[18..], out IntegrationKeyText? w) ? w! : throw new InvalidOperationException();
        ShouldBeKeyInvalid(await SendAsync(new PositionsRequest(), wrong), "wrong secret while the key is limited");
    }

    [Fact]
    public async Task L3_a_valid_key_on_a_request_that_also_carries_a_signed_in_person_is_the_uniform_refusal()
    {
        IntegrationKeyText key = Stored();

        foreach (Role role in Enum.GetValues<Role>())
        {
            int before = _hasher.Comparisons;
            (bool Reached, Exception? Error, IntegrationCaller Caller) result =
                await SendAsync(new PositionsRequest(), key, Support.FakeCurrentUser.As(role, _tenant));

            ShouldBeKeyInvalid(result, $"a key with a {role} signed in");
            (_hasher.Comparisons - before).ShouldBe(1, "the same hashing work as every other refusal");
        }

        (await SendAsync(new PositionsRequest(), key)).Reached.ShouldBeTrue("the same key alone is answered");
    }

    [Fact]
    public async Task L3_a_signed_in_person_without_a_key_is_the_same_uniform_refusal()
    {
        ShouldBeKeyInvalid(await SendAsync(new PositionsRequest(), null, Support.FakeCurrentUser.As(Role.Admin, _tenant)), "a staff session alone");
    }

    [Fact]
    public async Task A_staff_request_passes_through_untouched_without_reading_any_key()
    {
        var credential = new Presenting(Stored());
        var caller = new IntegrationCaller();
        bool reached = false;
        var behavior = new IntegrationRequestAuthorizationBehavior<StaffRequest, string>(credential, _directory, _hasher, _limiter, caller, new NobodyUser(), _clock);

        await behavior.Handle(new StaffRequest(), _ => { reached = true; return Task.FromResult("handled"); }, TestContext.Current.CancellationToken);

        reached.ShouldBeTrue();
        credential.Reads.ShouldBe(0);
        _directory.Lookups.ShouldBe(0);
        caller.KeyId.ShouldBeNull("a key never becomes anything on a staff request");
    }

    [Fact]
    public async Task AC6_the_staff_behaviour_refuses_an_integration_request_that_arrives_unverified()
    {
        var store = new Support.InMemoryIdentityStore();
        var behavior = new SecuredRequestAuthorizationBehavior<PositionsRequest, string>(new NobodyUser(), store, new IntegrationCaller(), _clock);
        bool reached = false;

        Exception error = await Should.ThrowAsync<AuthenticationFailedException>(() =>
            behavior.Handle(new PositionsRequest(), _ => { reached = true; return Task.FromResult("handled"); }, TestContext.Current.CancellationToken));

        ((AuthenticationFailedException)error).Code.ShouldBe("integration.key-invalid");
        reached.ShouldBeFalse();
    }

    [Fact]
    public void The_caller_is_set_once_and_prints_no_tenant()
    {
        var caller = new IntegrationCaller();
        Guid key = Guid.CreateVersion7();
        caller.Verified(key, _tenant);

        Should.Throw<InvalidOperationException>(() => caller.Verified(Guid.CreateVersion7(), Guid.CreateVersion7()));
        caller.KeyId.ShouldBe(key);
        caller.ToString().ShouldNotContain(_tenant.ToString());
        new StoredIntegrationKey(key, _tenant, [1, 2, 3], true, true, Now, null).ToString().ShouldBe($"StoredIntegrationKey {{ KeyId = {key} }}");
    }

    private sealed class NobodyUser : ICurrentUser
    {
        public bool IsAuthenticated => false;

        public Guid? UserId => null;

        public Guid? TenantId => null;

        public Guid? SessionId => null;

        public Role? Role => null;
    }
}
