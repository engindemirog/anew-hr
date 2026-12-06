using AnewHr.Application.Features.Pipeline;
using AnewHr.Application.Features.Pipeline.Commands.ArchiveApplication;
using AnewHr.Application.Features.Pipeline.Commands.MoveApplication;
using AnewHr.Application.Features.Pipeline.Commands.RestoreApplication;
using FluentValidation.Results;
using Shouldly;

namespace AnewHr.UnitTests.Pipeline;

/// <summary>
/// Spec 0011, AC-2 and AC-3 at the field: the rationale's bounds (9/10/1000/1001 after trimming, blank), the target
/// stage and the archive reason; an error never echoes the value, and the commands' text forms leave the rationale out.
/// </summary>
public sealed class DecisionValidatorTests
{
    private static readonly Guid Id = Guid.NewGuid();

    private static string Of(int length) => "  " + new string('r', length) + "\n ";

    private static IEnumerable<(string Property, string Code)> Errors(ValidationResult result) =>
        result.Errors.Select(e => (e.PropertyName, e.ErrorMessage));

    public static TheoryData<string, string?> Rationales => new()
    {
        { Of(9), DecisionRules.RationaleTooShort },
        { Of(10), null },
        { Of(1000), null },
        { Of(1001), DecisionRules.RationaleTooLong },
        { "     ", "validation.required" },
        { "\n\t \n", "validation.required" },
        { string.Empty, "validation.required" },

        // Characters are code points, as PostgreSQL's char_length counts them (review round 1, M-1): an emoji is
        // two UTF-16 units but one character.
        { "Uygun 👍👍👍", DecisionRules.RationaleTooShort },
        { " Uygun! 👍👍👍 ", null },
        { string.Concat(Enumerable.Repeat("👍", 1000)), null },
        { string.Concat(Enumerable.Repeat("👍", 1001)), DecisionRules.RationaleTooLong },
    };

    [Theory]
    [MemberData(nameof(Rationales))]
    public void AC2_every_decision_takes_a_rationale_of_10_to_1000_characters_after_trimming(string rationale, string? code)
    {
        // Spec 0020 (plan amendment A-3): whether a move needs its rationale depends on the direction, found after the
        // row is locked; the move validator checks a written one's bounds and leaves a blank one to the write path
        // (MoveApplicationCommandTests: a step back without a rationale is refused at its field).
        ValidationResult move = new MoveApplicationCommandValidator().Validate(new MoveApplicationCommand(Id, "Interview", null, rationale, 1));
        if (code is null or "validation.required")
        {
            move.IsValid.ShouldBeTrue();
        }
        else
        {
            Errors(move).ShouldBe([("Rationale", code)]);
        }

        ValidationResult[] results =
        [
            new ArchiveApplicationCommandValidator().Validate(new ArchiveApplicationCommand(Id, "Other", rationale, 1)),
            new RestoreApplicationCommandValidator().Validate(new RestoreApplicationCommand(Id, rationale, 1)),
        ];

        foreach (ValidationResult result in results)
        {
            if (code is null)
            {
                result.IsValid.ShouldBeTrue();
            }
            else
            {
                Errors(result).ShouldBe([("Rationale", code)]);
                result.Errors.ShouldAllBe(e => !e.ErrorMessage.Contains('r'.ToString() + 'r', StringComparison.Ordinal));
            }
        }
    }

    [Theory]
    [InlineData("", "validation.required")]
    [InlineData("Hired", MoveApplicationCommandValidator.StageInvalid)]
    [InlineData("interview", MoveApplicationCommandValidator.StageInvalid)]
    [InlineData("1", MoveApplicationCommandValidator.StageInvalid)]
    public void AC2_a_target_stage_is_one_of_the_four_by_its_exact_name(string stage, string code)
    {
        Errors(new MoveApplicationCommandValidator().Validate(new MoveApplicationCommand(Id, stage, null, PipelineTestBed.Rationale, 1))).ShouldBe([("ToStage", code)]);
    }

    [Theory]
    [InlineData("", "validation.required")]
    [InlineData("   ", "validation.required")]
    [InlineData("Rejected", ArchiveApplicationCommandValidator.ReasonInvalid)]
    [InlineData("other", ArchiveApplicationCommandValidator.ReasonInvalid)]
    [InlineData("5", ArchiveApplicationCommandValidator.ReasonInvalid)]
    public void AC3_a_missing_reason_or_one_not_in_the_list_is_refused_at_its_field(string reason, string code)
    {
        Errors(new ArchiveApplicationCommandValidator().Validate(new ArchiveApplicationCommand(Id, reason, PipelineTestBed.Rationale, 1))).ShouldBe([("Reason", code)]);
    }

    [Theory]
    [InlineData("DoesNotMeetCriteria")]
    [InlineData("CandidateWithdrew")]
    [InlineData("NoResponse")]
    [InlineData("OfferDeclined")]
    [InlineData("PositionClosedOrFilled")]
    [InlineData("Other")]
    public void AC3_each_of_the_six_reasons_is_accepted(string reason)
    {
        new ArchiveApplicationCommandValidator().Validate(new ArchiveApplicationCommand(Id, reason, PipelineTestBed.Rationale, 1)).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void AC8_no_command_shows_its_rationale_in_its_text_form()
    {
        const string Secret = "A rationale that must never reach a log line";

        new MoveApplicationCommand(Id, "Interview", "Other", Secret, 1).ToString().ShouldNotContain(Secret);
        new ArchiveApplicationCommand(Id, "Other", Secret, 1).ToString().ShouldNotContain(Secret);
        new RestoreApplicationCommand(Id, Secret, 1).ToString().ShouldNotContain(Secret);
        new HistoryLineView(DateTimeOffset.UnixEpoch, "Sena", ApplicationHistoryAction.Moved, null, Domain.Recruiting.ApplicationStage.Interview, null, Secret).ToString().ShouldNotContain(Secret);
    }
}
