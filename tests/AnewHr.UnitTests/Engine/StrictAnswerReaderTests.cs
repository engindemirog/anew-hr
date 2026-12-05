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

    public sealed record Outer(Inner Inner);

    public sealed record Inner(string Note, int Count);
}
