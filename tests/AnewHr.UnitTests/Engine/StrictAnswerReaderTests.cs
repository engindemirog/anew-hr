using System.Text.Json;
using AnewHr.Application.Common.Engine;
using Shouldly;

namespace AnewHr.UnitTests.Engine;

/// <summary>Spec 0013, AC-7 (BR-05): the schema sent to the provider and the strict reading of an answer.</summary>
public sealed class StrictAnswerReaderTests
{
    [Fact]
    public void The_schema_closes_every_object_requires_every_field_and_lists_the_enum_names()
    {
        JsonElement schema = StrictAnswerReader.SchemaOf<EngineGatewayTests.ProbeAnswer>();

        schema.GetProperty("type").ToString().ShouldContain("object");
        schema.GetProperty("additionalProperties").GetBoolean().ShouldBeFalse();
        schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()).ShouldBe(["label", "verdict", "quotes"], ignoreOrder: true);
        JsonElement verdict = schema.GetProperty("properties").GetProperty("verdict");
        verdict.GetProperty("enum").EnumerateArray().Select(e => e.GetString()).ShouldBe(["met", "notMet", "uncertain"]);
        schema.GetProperty("properties").GetProperty("label").GetProperty("type").ToString().ShouldBe("string", "not nullable");
    }

    [Fact]
    public void A_nested_object_is_closed_and_fully_required_too()
    {
        JsonElement schema = StrictAnswerReader.SchemaOf<Outer>();
        JsonElement inner = schema.GetProperty("properties").GetProperty("inner");

        inner.GetProperty("additionalProperties").GetBoolean().ShouldBeFalse();
        inner.GetProperty("required").EnumerateArray().Select(e => e.GetString()).ShouldBe(["note", "count"], ignoreOrder: true);
    }

    [Fact]
    public void An_exact_answer_is_read_as_given_and_anything_else_is_not()
    {
        StrictAnswerReader.TryRead("""{"inner":{"note":"n","count":2}}""", out Outer? read).ShouldBeTrue();
        read!.Inner.ShouldBe(new Inner("n", 2));

        StrictAnswerReader.TryRead("""{"inner":{"note":"n","count":"2"}}""", out Outer? _).ShouldBeFalse("a number as a string");
        StrictAnswerReader.TryRead("""{"inner":{"note":"n"}}""", out Outer? _).ShouldBeFalse("a nested missing field");
        StrictAnswerReader.TryRead("""{"inner":{"note":"n","count":2,"x":1}}""", out Outer? _).ShouldBeFalse("a nested extra field");
        StrictAnswerReader.TryRead("""{"Inner":{"note":"n","count":2}}""", out Outer? _).ShouldBeFalse("names are exact");
        StrictAnswerReader.TryRead("null", out Outer? _).ShouldBeFalse();
        StrictAnswerReader.TryRead("""[{"inner":{"note":"n","count":2}}]""", out Outer? _).ShouldBeFalse();
        StrictAnswerReader.TryRead(null, out Outer? _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("met", true)]
    [InlineData("notMet", true)]
    [InlineData("uncertain", true)]
    [InlineData("MET", false)]
    [InlineData("Met", false)]
    [InlineData("NotMet", false)]
    [InlineData("notmet", false)]
    [InlineData("met, notMet", false)]
    [InlineData("met,notMet", false)]
    [InlineData(" met", false)]
    [InlineData("met ", false)]
    [InlineData("0", false)]
    [InlineData("", false)]
    public void AC7_an_enum_is_read_only_by_one_of_the_exact_names_the_schema_lists(string value, bool accepted)
    {
        string answer = $$"""{"label":"Backend","verdict":"{{value}}","quotes":[]}""";

        StrictAnswerReader.TryRead(answer, out EngineGatewayTests.ProbeAnswer? read).ShouldBe(accepted, $"verdict \"{value}\"");
        if (accepted)
        {
            JsonElement schema = StrictAnswerReader.SchemaOf<EngineGatewayTests.ProbeAnswer>();
            schema.GetProperty("properties").GetProperty("verdict").GetProperty("enum").EnumerateArray().Select(e => e.GetString()).ShouldContain(value);
            read!.Verdict.ToString().ShouldBe(value, StringCompareShould.IgnoreCase);
        }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("2.0")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("[\"met\"]")]
    [InlineData("{\"value\":\"met\"}")]
    public void AC7_an_enum_given_as_anything_but_a_string_is_not_an_answer(string value)
    {
        StrictAnswerReader.TryRead($$"""{"label":"Backend","verdict":{{value}},"quotes":[]}""", out EngineGatewayTests.ProbeAnswer? _).ShouldBeFalse(value);
    }

    [Fact]
    public void AC7_a_nullable_enum_is_read_by_its_exact_name_or_null_and_its_schema_lists_both()
    {
        StrictAnswerReader.TryRead("""{"verdict":"notMet"}""", out MaybeVerdict? read).ShouldBeTrue();
        read!.Verdict.ShouldBe(EngineGatewayTests.ProbeVerdict.NotMet);
        StrictAnswerReader.TryRead("""{"verdict":null}""", out read).ShouldBeTrue();
        read!.Verdict.ShouldBeNull();
        StrictAnswerReader.TryRead("""{"verdict":"NotMet"}""", out MaybeVerdict? _).ShouldBeFalse();

        JsonElement verdict = StrictAnswerReader.SchemaOf<MaybeVerdict>().GetProperty("properties").GetProperty("verdict");
        verdict.GetProperty("enum").EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Null ? null : e.GetString()).ShouldBe(["met", "notMet", "uncertain", null]);
    }

    [Fact]
    public void A_written_enum_uses_the_same_exact_names()
    {
        JsonSerializer.Serialize(EngineGatewayTests.ProbeVerdict.NotMet, StrictAnswerReader.Options).ShouldBe("\"notMet\"");
    }

    public sealed record MaybeVerdict(EngineGatewayTests.ProbeVerdict? Verdict);

    public sealed record Outer(Inner Inner);

    public sealed record Inner(string Note, int Count);
}
