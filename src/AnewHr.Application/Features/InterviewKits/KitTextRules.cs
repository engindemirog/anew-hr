using AnewHr.Domain.CandidateEngine;
using FluentValidation;

namespace AnewHr.Application.Features.InterviewKits;

/// <summary>The kit's text rules as validation (spec 0018, Limits): codes the web app translates, checked after access.</summary>
public static class KitTextRules
{
    public const string QuestionLength = "kit.question-length";
    public const string ListenForLength = "kit.listen-for-length";
    public const string LineBreak = "kit.line-break";
    public const string CriterionRequired = "kit.criterion-required";

    /// <summary>A question: present, no line break, 10–500 characters after trimming (code points).</summary>
    public static void Question<T>(IRuleBuilderInitial<T, string?> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .Must(q => q is not null).WithMessage(QuestionLength)
            .Must(q => !InterviewTexts.HasLineBreak(q!)).WithMessage(LineBreak)
            .Must(q => InterviewTexts.LengthOf(q!) is >= InterviewTexts.QuestionMin and <= InterviewTexts.QuestionMax).WithMessage(QuestionLength);

    /// <summary>A listen-for line: when <paramref name="optional"/>, none or blank is allowed; otherwise no line break and 10–300 characters.</summary>
    public static void ListenFor<T>(IRuleBuilderInitial<T, string?> rule, bool optional) =>
        rule.Cascade(CascadeMode.Stop)
            .Must(l => (optional && string.IsNullOrWhiteSpace(l)) || l is not null).WithMessage(ListenForLength)
            .Must(l => (optional && string.IsNullOrWhiteSpace(l)) || !InterviewTexts.HasLineBreak(l!)).WithMessage(LineBreak)
            .Must(l => (optional && string.IsNullOrWhiteSpace(l)) || InterviewTexts.LengthOf(l!) is >= InterviewTexts.ListenForMin and <= InterviewTexts.ListenForMax).WithMessage(ListenForLength);
}
