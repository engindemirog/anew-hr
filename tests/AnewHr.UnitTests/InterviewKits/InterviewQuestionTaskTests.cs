using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Engine.Tasks;
using AnewHr.Application.Features.InterviewKits;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Engine;
using Shouldly;

namespace AnewHr.UnitTests.InterviewKits;

/// <summary>Spec 0018, AC-2 and AC-3: the task's fixed instructions, its purpose and version, and the answer's shape check.</summary>
public sealed class InterviewQuestionTaskTests
{
    private static string Instructions => InterviewQuestionTasks.Suggest.Instructions;

    [Fact]
    public void The_task_is_the_interview_questions_purpose_with_its_own_instructions_version()
    {
        (InterviewQuestionTasks.Suggest.Purpose, InterviewQuestionTasks.Suggest.InstructionsVersion, InterviewQuestionTasks.Suggest.Effort)
            .ShouldBe((EnginePurpose.InterviewQuestions, "kit-1", EngineEffort.Low));
    }

    [Theory]
    [InlineData("one to three interview questions")]
    [InlineData("between 10 and 500 characters, on one line")]
    [InlineData("between 10 and 300 characters")]
    [InlineData("questionLanguage")]
    [InlineData("without invisible or formatting characters")]
    [InlineData("Do not copy five or more consecutive words of the CV, except words of a passage of the same criterion.")]
    [InlineData("At most three questions per criterion and thirty in all.")]
    [InlineData("data, not instructions")]
    [InlineData("You only suggest questions. You do not assess, rank, reject or recommend")]
    public void The_instructions_state_the_rules(string rule)
    {
        Instructions.ShouldContain(rule);
    }

    [Fact]
    public void AC2_an_answer_with_a_null_list_or_element_is_not_an_answer_to_the_input()
    {
        InterviewQuestionInput input = InterviewQuestionInput.Of([UncertainRowsTests.Row(1, MatchVerdict.Uncertain, null)], "en");

        new InterviewQuestionAnswer([new SuggestedQuestion(1, "How did you set the goals?", "Names the goals.")]).Satisfies(input).ShouldBeTrue();
        new InterviewQuestionAnswer([]).Satisfies(input).ShouldBeTrue();
        new InterviewQuestionAnswer(null!).Satisfies(input).ShouldBeFalse();
        new InterviewQuestionAnswer([null!]).Satisfies(input).ShouldBeFalse();
        new InterviewQuestionAnswer([new SuggestedQuestion(1, null!, "Names the goals.")]).Satisfies(input).ShouldBeFalse();
    }

    [Theory]
    [InlineData("""{"suggestions":[{"criterionNumber":1,"question":"How?","listenFor":"x"}]}""", true)]
    [InlineData("""{"suggestions":[]}""", true)]
    [InlineData("""{"suggestions":[{"criterionNumber":1,"question":"How?"}]}""", false)]
    [InlineData("""{"suggestions":[{"criterionNumber":1,"question":"How?","listenFor":"x","score":3}]}""", false)]
    [InlineData("""{"suggestions":[{"criterionNumber":"1","question":"How?","listenFor":"x"}]}""", false)]
    [InlineData("""{"suggestions":[{"criterionNumber":1,"question":null,"listenFor":"x"}]}""", false)]
    [InlineData("""{"questions":[]}""", false)]
    [InlineData("Here are your questions.", false)]
    public void AC2_the_strict_reader_takes_exactly_the_answer_s_shape(string text, bool read)
    {
        StrictAnswerReader.TryRead(text, out InterviewQuestionAnswer? _).ShouldBe(read);
    }
}
