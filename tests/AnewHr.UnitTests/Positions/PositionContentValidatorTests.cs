using AnewHr.Application.Features.Positions.Commands.CreatePosition;
using AnewHr.Application.Features.Positions.Commands.EditPosition;
using FluentValidation;
using FluentValidation.Results;
using Shouldly;

namespace AnewHr.UnitTests.Positions;

/// <summary>
/// Spec 0008, AC-3: the field limits of create and edit, at and one past each limit. Both commands
/// share the rules; each is tested on its own so neither can drop them.
/// </summary>
public sealed class PositionContentValidatorTests
{
    private static readonly string Title150 = new('t', 150);
    private static readonly string Unit100 = new('u', 100);
    private static readonly string Posting20000 = new('p', 20_000);

    public static TheoryData<string> Commands => ["create", "edit"];

    private static ValidationResult Validate(string command, string? title = "Backend Developer", string? unit = "Engineering", string? postingText = "We are hiring.") =>
        command == "create"
            ? new CreatePositionCommandValidator().Validate(new CreatePositionCommand(title!, unit!, null, postingText!))
            : new EditPositionCommandValidator().Validate(new EditPositionCommand(Guid.NewGuid(), title!, unit!, null, postingText!, 1));

    private static string[] ErrorsOf(ValidationResult result, string property) =>
        result.Errors.Where(e => e.PropertyName == property).Select(e => e.ErrorMessage).ToArray();

    [Theory]
    [MemberData(nameof(Commands))]
    public void AC3_the_longest_title_unit_and_posting_text_are_accepted(string command)
    {
        Validate(command, Title150, Unit100, Posting20000).IsValid.ShouldBeTrue();
        Validate(command, $"  {Title150}  ", $"  {Unit100} ").IsValid.ShouldBeTrue(); // the limits count after trimming
    }

    [Theory]
    [MemberData(nameof(Commands))]
    public void AC3_an_empty_posting_text_is_accepted_for_a_draft(string command)
    {
        Validate(command, postingText: string.Empty).IsValid.ShouldBeTrue();
        Validate(command, postingText: null).IsValid.ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(Commands))]
    public void AC3_a_151_character_title_is_too_long(string command) =>
        ErrorsOf(Validate(command, title: Title150 + "x"), "Title").ShouldBe(["validation.too-long"]);

    [Theory]
    [MemberData(nameof(Commands))]
    public void AC3_a_101_character_unit_is_too_long(string command) =>
        ErrorsOf(Validate(command, unit: Unit100 + "x"), "Unit").ShouldBe(["validation.too-long"]);

    [Theory]
    [MemberData(nameof(Commands))]
    public void AC3_a_20001_character_posting_text_is_too_long(string command) =>
        ErrorsOf(Validate(command, postingText: Posting20000 + "x"), "PostingText").ShouldBe(["validation.too-long"]);

    [Theory]
    [MemberData(nameof(Commands))]
    public void AC3_an_empty_title_or_unit_is_required(string command)
    {
        foreach (string? empty in new[] { null, string.Empty, "   ", "\n\t" })
        {
            ValidationResult result = Validate(command, title: empty, unit: empty);
            ErrorsOf(result, "Title").ShouldBe(["validation.required"]);
            ErrorsOf(result, "Unit").ShouldBe(["validation.required"]);
        }
    }

    [Fact]
    public void The_validators_are_found_by_the_pipeline()
    {
        // The validation behavior resolves IValidator<TRequest>: both are concrete validators of their command.
        typeof(IValidator<CreatePositionCommand>).IsAssignableFrom(typeof(CreatePositionCommandValidator)).ShouldBeTrue();
        typeof(IValidator<EditPositionCommand>).IsAssignableFrom(typeof(EditPositionCommandValidator)).ShouldBeTrue();
    }
}
