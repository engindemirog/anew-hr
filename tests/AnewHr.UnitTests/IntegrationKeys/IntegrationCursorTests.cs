using System.Buffers.Text;
using System.Text;
using AnewHr.Application.Features.IntegrationApi;
using Shouldly;

namespace AnewHr.UnitTests.IntegrationKeys;

/// <summary>Spec 0023, AC-3 and AC-4: continuation markers read back exactly; malformed and other lists' markers are refused.</summary>
public sealed class IntegrationCursorTests
{
    private static string Raw(string text) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(text));

    [Fact]
    public void AC3_a_positions_marker_reads_back_its_year_and_number()
    {
        string marker = IntegrationCursor.ForPosition(2026, 17);

        IntegrationCursor.TryReadPosition(marker, out (int Year, int Number) after).ShouldBeTrue();
        after.ShouldBe((2026, 17));
        marker.ShouldNotContain("=");
        marker.ShouldNotContain("+");
        marker.ShouldNotContain("/");
    }

    [Fact]
    public void AC4_an_applications_marker_reads_back_its_position_time_and_id()
    {
        var at = new DateTimeOffset(2026, 12, 7, 9, 0, 0, 123, TimeSpan.Zero).AddTicks(4560);
        Guid id = Guid.CreateVersion7();
        string marker = IntegrationCursor.ForApplication("POZ-2026-001", at, id);

        IntegrationCursor.TryReadApplication(marker, out (string Position, DateTimeOffset AppliedAt, Guid Id) after).ShouldBeTrue();
        after.ShouldBe(("POZ-2026-001", at, id));
    }

    public static TheoryData<string?> NotAPositionsMarker() =>
    [
        string.Empty,
        "%%%",
        "p1.2026.17",
        Raw("p1.2026.17") + "=",
        Raw("p2.2026.17"),
        Raw("p1.2026"),
        Raw("p1.2026.17.1"),
        Raw("p1.2026.017"),
        Raw("p1.+2026.17"),
        Raw("p1.2026.-1"),
        Raw("p1.2026.0"),
        Raw("p1. 2026.17"),
        Raw("p1.99999999999.1"),
        IntegrationCursor.ForApplication("POZ-2026-001", DateTimeOffset.UnixEpoch, Guid.CreateVersion7()),
        Convert.ToBase64String([0xff, 0xfe, 0xfd]),
        new string('A', 300),
    ];

    [Theory]
    [MemberData(nameof(NotAPositionsMarker))]
    public void AC3_a_malformed_marker_or_one_of_another_list_is_refused_for_positions(string? marker) =>
        IntegrationCursor.TryReadPosition(marker, out _).ShouldBeFalse(marker);

    public static TheoryData<string?> NotAnApplicationsMarker() =>
    [
        string.Empty,
        IntegrationCursor.ForPosition(2026, 1),
        Raw("a1.POZ-2026-001.123"),
        Raw($"a1.POZ-2026-001.123.{Guid.CreateVersion7():D}"),
        Raw($"a1..123.{Guid.CreateVersion7():N}"),
        Raw($"a1.POZ-2026-001.-5.{Guid.CreateVersion7():N}"),
        Raw($"a1.POZ-2026-001.0123.{Guid.CreateVersion7():N}"),
        Raw($"a1.POZ-2026-001.99999999999999999999.{Guid.CreateVersion7():N}"),
        Raw($"a2.POZ-2026-001.123.{Guid.CreateVersion7():N}"),
    ];

    [Theory]
    [MemberData(nameof(NotAnApplicationsMarker))]
    public void AC4_a_malformed_marker_or_one_of_another_list_is_refused_for_applications(string? marker) =>
        IntegrationCursor.TryReadApplication(marker, out _).ShouldBeFalse(marker);

    [Theory]
    [InlineData(null, true, 50)]
    [InlineData("1", true, 1)]
    [InlineData("100", true, 100)]
    [InlineData("0", false, 0)]
    [InlineData("101", false, 0)]
    [InlineData("", false, 0)]
    [InlineData("50.0", false, 0)]
    [InlineData("+5", false, 0)]
    [InlineData(" 5", false, 0)]
    [InlineData("abc", false, 0)]
    [InlineData("0050", false, 0)]
    public void AC3_a_page_size_is_absent_or_1_to_100_in_plain_digits(string? text, bool valid, int size)
    {
        IntegrationPaging.TryReadSize(text, out int read).ShouldBe(valid);
        if (valid)
        {
            read.ShouldBe(size);
        }
    }
}
