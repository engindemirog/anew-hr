using AnewHr.Application.Features.Setup.Commands.RunSetup;
using FluentValidation.Results;
using Shouldly;

namespace AnewHr.UnitTests.Setup;

/// <summary>Spec 0002, AC-3: each refusal names the field concerned.</summary>
public sealed class RunSetupCommandValidatorTests
{
    private static readonly RunSetupCommand Valid = new("Acme", "Ada Admin", "ada@acme.test", new string('p', 12));

    private static IEnumerable<string> FailedFields(RunSetupCommand command)
    {
        ValidationResult result = new RunSetupCommandValidator().Validate(command);
        return result.Errors.Select(e => e.PropertyName).Distinct();
    }

    [Fact]
    public void Valid_setup_passes() => FailedFields(Valid).ShouldBeEmpty();

    [Theory]
    [InlineData(11, false)]
    [InlineData(12, true)]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public void Password_length_boundaries(int length, bool accepted)
    {
        IEnumerable<string> failed = FailedFields(Valid with { Password = new string('p', length) });
        if (accepted)
        {
            failed.ShouldBeEmpty();
        }
        else
        {
            failed.ShouldBe([nameof(RunSetupCommand.Password)]);
        }
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("a@b")]
    [InlineData("a@@b.test")]
    [InlineData("@acme.test")]
    [InlineData("a b@acme.test")]
    [InlineData("")]
    public void Invalid_email_is_refused_on_the_email_field(string email) =>
        FailedFields(Valid with { Email = email }).ShouldBe([nameof(RunSetupCommand.Email)]);

    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Organization_name_boundaries(object value, bool accepted)
    {
        string name = value is int length ? new string('o', length) : (string)value;
        IEnumerable<string> failed = FailedFields(Valid with { OrganizationName = name });
        failed.ShouldBe(accepted ? [] : [nameof(RunSetupCommand.OrganizationName)]);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Person_name_boundaries(object value, bool accepted)
    {
        string name = value is int length ? new string('n', length) : (string)value;
        IEnumerable<string> failed = FailedFields(Valid with { FullName = name });
        failed.ShouldBe(accepted ? [] : [nameof(RunSetupCommand.FullName)]);
    }
}
