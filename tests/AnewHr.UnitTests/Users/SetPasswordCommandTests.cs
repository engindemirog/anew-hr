using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.SetupLinks.Commands.SetPassword;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using Shouldly;
using static AnewHr.UnitTests.Users.UserManagementTestBed;

namespace AnewHr.UnitTests.Users;

/// <summary>Spec 0005, AC-3, AC-4, AC-10, AC-11: setting the password through a setup link.</summary>
public sealed class SetPasswordCommandTests
{
    private const string Password = "a brand new password";
    private readonly UserManagementTestBed _bed = new();
    private readonly User _rita;
    private readonly string _token;

    public SetPasswordCommandTests()
    {
        _rita = _bed.Add("Rita", status: UserStatus.Invited);
        var token = _bed.Tokens.Create();
        _token = token.Token;
        _bed.Store.SetupLinks.Add(new SetupLink(Guid.NewGuid(), _bed.TenantId, _rita.Id, token.Hash, Start));
    }

    private Task SetAsync(string token, string password = Password) =>
        new SetPasswordCommandHandler(_bed.Store, _bed.Tokens, _bed.Hasher, _bed.Store, _bed.Store, _bed.Time)
            .Handle(new SetPasswordCommand(token, password, password), Ct);

    [Fact]
    public async Task The_link_sets_the_password_once_and_the_user_becomes_active()
    {
        await SetAsync(_token);

        _rita.Status.ShouldBe(UserStatus.Active);
        _bed.Hasher.Verify(_rita.PasswordHash!, Password).ShouldBeTrue();
        _rita.CanSignIn.ShouldBeTrue();
        UserChangeRecord record = _bed.Store.ChangeRecords.ShouldHaveSingleItem();
        (record.Kind, record.UserId, record.ActorUserId, record.TenantId).ShouldBe((UserChangeKind.PasswordSet, _rita.Id, _rita.Id, _bed.TenantId));

        (await Should.ThrowAsync<ConflictException>(() => SetAsync(_token, "another password!!"))).Code.ShouldBe(ConflictException.SetupLinkInvalid);
        _bed.Hasher.Verify(_rita.PasswordHash!, Password).ShouldBeTrue();
    }

    [Fact]
    public async Task An_unknown_or_expired_link_sets_nothing()
    {
        (await Should.ThrowAsync<ConflictException>(() => SetAsync("not-a-link"))).Code.ShouldBe(ConflictException.SetupLinkInvalid);
        _bed.Time.Advance(SetupLink.Lifetime);
        (await Should.ThrowAsync<ConflictException>(() => SetAsync(_token))).Code.ShouldBe(ConflictException.SetupLinkInvalid);

        _rita.Status.ShouldBe(UserStatus.Invited);
        _bed.Store.ChangeRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_deactivated_users_link_sets_nothing()
    {
        _rita.Deactivate();

        (await Should.ThrowAsync<ConflictException>(() => SetAsync(_token))).Code.ShouldBe(ConflictException.SetupLinkInvalid);
        _rita.PasswordHash.ShouldBeNull();
    }

    [Theory]
    [InlineData(11, 11, "Password", "validation.password-length")]
    [InlineData(129, 129, "Password", "validation.password-length")]
    [InlineData(12, 13, "RepeatPassword", "validation.passwords-differ")]
    public void Lengths_outside_12_to_128_and_two_different_entries_are_refused(int length, int repeatLength, string field, string code)
    {
        var result = new SetPasswordCommandValidator().Validate(new SetPasswordCommand("t", new string('p', length), new string('p', repeatLength)));

        result.Errors.ShouldContain(e => e.PropertyName == field && e.ErrorMessage == code);
    }

    [Theory]
    [InlineData(12)]
    [InlineData(128)]
    public void Lengths_12_and_128_are_accepted(int length)
    {
        string password = new('p', length);

        new SetPasswordCommandValidator().Validate(new SetPasswordCommand("t", password, password)).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Neither_the_link_nor_the_password_prints()
    {
        string printed = new SetPasswordCommand(_token, Password, Password).ToString();

        printed.ShouldNotContain(_token);
        printed.ShouldNotContain(Password);
    }
}
