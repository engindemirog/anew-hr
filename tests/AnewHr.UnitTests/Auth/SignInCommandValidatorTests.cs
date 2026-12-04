using AnewHr.Application.Features.Auth.Commands.SignIn;
using AnewHr.Domain.Identity;
using Shouldly;

namespace AnewHr.UnitTests.Auth;

/// <summary>Review round 1, L-2: an e-mail longer than any stored address is refused as input.</summary>
public sealed class SignInCommandValidatorTests
{
    private static readonly SignInCommandValidator Validator = new();

    private static string EmailOfLength(int length) => new string('a', length - "@acme.test".Length) + "@acme.test";

    [Fact]
    public void Email_of_the_stored_maximum_is_accepted()
    {
        Validator.Validate(new SignInCommand(EmailOfLength(User.EmailMaxLength), "password")).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Email_one_over_the_stored_maximum_is_refused()
    {
        Validator.Validate(new SignInCommand(EmailOfLength(User.EmailMaxLength + 1), "password"))
            .Errors.ShouldHaveSingleItem().ErrorMessage.ShouldBe("validation.too-long");
    }
}
