using AnewHr.Application.Features.Criteria.Commands.AddCriterion;
using AnewHr.Application.Features.Criteria.Commands.EditCriterion;
using AnewHr.Application.Features.Criteria.Commands.MoveCriterion;
using FluentValidation.Results;
using Shouldly;

namespace AnewHr.UnitTests.Criteria;

/// <summary>
/// Spec 0009, Requirement 2 (AC-2): the field rules of add and edit, at and one past each limit. Both
/// commands share the rules; each is tested on its own so neither can drop them.
/// </summary>
public sealed class CriterionValidatorTests
{
    private static readonly string Text200 = new('t', 200);
    private static readonly string Note500 = new('n', 500);

    public static TheoryData<string> Commands => ["add", "edit"];

    private static ValidationResult Validate(string command, string? text = "5+ years of backend", string? type = "Required", string? note = "CV") =>
        command == "add"
            ? new AddCriterionCommandValidator().Validate(new AddCriterionCommand(Guid.NewGuid(), text!, type!, note!, 1))
            : new EditCriterionCommandValidator().Validate(new EditCriterionCommand(Guid.NewGuid(), Guid.NewGuid(), text!, type!, note!, 1));

    private static string[] ErrorsOf(ValidationResult result, string property) =>
        [.. result.Errors.Where(e => e.PropertyName == property).Select(e => e.ErrorMessage)];

    [Theory]
    [MemberData(nameof(Commands))]
    public void AC2_a_200_character_text_and_a_500_character_note_are_accepted(string command)
    {
        Validate(command, Text200, "Preferred", Note500).IsValid.ShouldBeTrue();
        Validate(command, $"  {Text200} ", "Required", $"\n {Note500}  \n").IsValid.ShouldBeTrue(); // the limits count after trimming
    }

    [Theory]
    [MemberData(nameof(Commands))]
    public void AC2_a_201_character_text_is_too_long(string command) =>
        ErrorsOf(Validate(command, text: Text200 + "t"), "Text").ShouldBe(["validation.too-long"]);

    [Theory]
    [MemberData(nameof(Commands))]
    public void AC2_a_501_character_note_is_too_long(string command) =>
        ErrorsOf(Validate(command, note: Note500 + "n"), "Note").ShouldBe(["validation.too-long"]);

    /// <summary>
    /// Spec 0014 review round 1, L-5 (plan amendment A-12, a small change to 0009's behaviour): the limits count code
    /// points, as the database's <c>varchar(n)</c> does (Known traps), not UTF-16 units. 200 emoji (400 units) are a
    /// 200-character text; 201 are too long.
    /// </summary>
    [Theory]
    [MemberData(nameof(Commands))]
    public void AC2_L5_the_limits_count_characters_not_UTF16_units(string command)
    {
        string text200 = string.Concat(Enumerable.Repeat("😀", 200));
        string note500 = string.Concat(Enumerable.Repeat("𝒩", 500));

        Validate(command, text200, "Required", note500).IsValid.ShouldBeTrue();
        ErrorsOf(Validate(command, text: text200 + "😀"), "Text").ShouldBe(["validation.too-long"]);
        ErrorsOf(Validate(command, note: note500 + "𝒩"), "Note").ShouldBe(["validation.too-long"]);
    }

    [Theory]
    [MemberData(nameof(Commands))]
    public void AC2_an_empty_or_blank_text_or_note_is_required(string command)
    {
        foreach (string? blank in new[] { null, string.Empty, "   ", "\n\t " })
        {
            ErrorsOf(Validate(command, text: blank), "Text").ShouldBe(["validation.required"]);
            ErrorsOf(Validate(command, note: blank), "Note").ShouldBe(["validation.required"]);
        }
    }

    [Theory]
    [InlineData("add", "Line one\nLine two")]
    [InlineData("add", "Line one\r\nLine two")]
    [InlineData("add", "Line one\rLine two")]
    [InlineData("edit", "Line one\nLine two")]
    public void AC2_a_text_holding_a_line_break_is_refused(string command, string text) =>
        ErrorsOf(Validate(command, text: text), "Text").ShouldBe(["validation.single-line"]);

    [Theory]
    [InlineData("add", 0x0B)]
    [InlineData("edit", 0x0C)]
    [InlineData("edit", 0x85)]
    [InlineData("add", 0x2028)]
    [InlineData("edit", 0x2029)]
    public void AC2_a_text_holding_any_other_line_break_is_refused(string command, int lineBreak) =>
        ErrorsOf(Validate(command, text: $"Line one{(char)lineBreak}Line two"), "Text").ShouldBe(["validation.single-line"]);

    [Theory]
    [MemberData(nameof(Commands))]
    public void AC2_a_line_break_around_the_text_is_trimmed_and_the_note_may_span_lines(string command) =>
        Validate(command, text: "\nOne line\n", note: "CV,\nreference call").IsValid.ShouldBeTrue();

    [Theory]
    [InlineData("add", null, "validation.required")]
    [InlineData("add", "", "validation.required")]
    [InlineData("add", "Mandatory", "criteria.type-invalid")]
    [InlineData("add", "required", "criteria.type-invalid")]
    [InlineData("edit", "0", "criteria.type-invalid")]
    [InlineData("edit", " Required", "criteria.type-invalid")]
    [InlineData("edit", null, "validation.required")]
    public void AC2_a_missing_or_unknown_type_is_refused(string command, string? type, string code) =>
        ErrorsOf(Validate(command, type: type), "Type").ShouldBe([code]);

    [Theory]
    [InlineData("up", true)]
    [InlineData("down", true)]
    [InlineData("Up", false)]
    [InlineData("left", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void AC4_a_move_goes_up_or_down_only(string? direction, bool valid)
    {
        ValidationResult result = new MoveCriterionCommandValidator().Validate(new MoveCriterionCommand(Guid.NewGuid(), Guid.NewGuid(), direction!, 1));

        result.IsValid.ShouldBe(valid);
        if (!valid)
        {
            ErrorsOf(result, "Direction").ShouldBe(["criteria.direction-invalid"]);
        }
    }
}
