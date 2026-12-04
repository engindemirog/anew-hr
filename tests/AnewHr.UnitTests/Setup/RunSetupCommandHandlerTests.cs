using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Setup.Commands.RunSetup;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Tenancy;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.UnitTests.Setup;

/// <summary>Spec 0002, AC-1 and AC-2.</summary>
public sealed class RunSetupCommandHandlerTests
{
    private readonly InMemoryIdentityStore _store = new();
    private readonly FakePasswordHasher _hasher = new();

    private readonly InMemoryLanguageStore _languages = new();

    private RunSetupCommandHandler Handler() => new(_store, _store, _languages, _hasher, _store, new FakeTimeProvider());

    [Fact]
    public async Task Setup_creates_the_tenant_and_its_administrator_with_a_hashed_password()
    {
        await Handler().Handle(new RunSetupCommand("  Acme  ", " Ada Admin ", " Ada@Acme.test ", "correct horse battery"), TestContext.Current.CancellationToken);

        Tenant tenant = _store.Tenants.ShouldHaveSingleItem();
        tenant.Name.ShouldBe("Acme");
        User admin = _store.Users.ShouldHaveSingleItem();
        admin.TenantId.ShouldBe(tenant.Id);
        admin.FullName.ShouldBe("Ada Admin");
        admin.Role.ShouldBe(Role.Admin);
        admin.NormalizedEmail.ShouldBe("ADA@ACME.TEST");
        admin.PasswordHash.ShouldNotBe("correct horse battery");
        _hasher.Verify(admin.PasswordHash!, "correct horse battery").ShouldBeTrue();
    }

    [Fact]
    public async Task Setup_is_refused_when_a_tenant_exists()
    {
        await Handler().Handle(new RunSetupCommand("Acme", "Ada", "ada@acme.test", "correct horse battery"), TestContext.Current.CancellationToken);

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() =>
            Handler().Handle(new RunSetupCommand("Other", "Bob", "bob@other.test", "correct horse battery"), TestContext.Current.CancellationToken));

        refused.Code.ShouldBe(ConflictException.SetupAlreadyDone);
        _store.Tenants.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Losing_a_concurrent_setup_reports_setup_already_done()
    {
        _store.CollideOnNextSave = true;

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() =>
            Handler().Handle(new RunSetupCommand("Acme", "Ada", "ada@acme.test", "correct horse battery"), TestContext.Current.CancellationToken));

        refused.Code.ShouldBe(ConflictException.SetupAlreadyDone);
    }

    [Fact]
    public async Task Setup_offers_english_as_the_default_and_turkish()
    {
        // Spec 0006, AC-1.
        await Handler().Handle(new RunSetupCommand("Acme", "Ada", "ada@acme.test", "correct horse battery"), TestContext.Current.CancellationToken);

        Tenant tenant = _store.Tenants.ShouldHaveSingleItem();
        _languages.Languages.Select(l => (l.TenantId, l.Tag, l.Name, l.IsDefault, l.IsBuiltIn)).ShouldBe(
            [(tenant.Id, "en", "English", true, true), (tenant.Id, "tr", "Türkçe", false, true)]);
    }
}
