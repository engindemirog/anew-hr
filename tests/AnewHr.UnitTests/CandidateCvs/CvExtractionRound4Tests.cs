using System.Reflection;
using AnewHr.Application.Common.Documents;
using AnewHr.Infrastructure.Documents;
using Shouldly;
using UglyToad.PdfPig.Filters;

namespace AnewHr.UnitTests.CandidateCvs;

/// <summary>
/// Spec 0015, AC-2, fix round 4 (review I-1): the filter tripwire reads the guard's own registrations, not a list written
/// in the test — every name PdfPig registers is decided by the guard for the same PdfPig filter, and every filter PdfPig
/// ships is decided.
/// </summary>
public sealed class CvExtractionRound4Tests
{
    private static IReadOnlyDictionary<string, IFilter> PdfPigRegistry()
    {
        FieldInfo field = typeof(BaseFilterProvider).GetField("FilterInstances", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("PdfPig's BaseFilterProvider.FilterInstances is gone: decide the guard's filters again.");
        return (IReadOnlyDictionary<string, IFilter>)field.GetValue(DefaultFilterProvider.Instance)!;
    }

    [Fact]
    public void AC2_I1_the_guard_decides_every_name_pdfpig_registers_for_the_same_filter()
    {
        IReadOnlyDictionary<string, IFilter> pdfPig = PdfPigRegistry();
        IReadOnlyDictionary<string, IFilter> guard = PdfDecodeGuard.For(CvLimits.Default).Decisions;

        guard.Keys.Order(StringComparer.Ordinal).ShouldBe(pdfPig.Keys.Order(StringComparer.Ordinal));
        foreach ((string name, IFilter filter) in pdfPig)
        {
            guard[name].GetType().ShouldBe(filter.GetType(), name);
        }
    }

    [Fact]
    public void AC2_I1_every_filter_pdfpig_ships_is_decided_by_the_guard()
    {
        Type[] shipped =
        [
            .. typeof(IFilter).Assembly.GetTypes()
                .Where(t => typeof(IFilter).IsAssignableFrom(t) && t is { IsInterface: false, IsAbstract: false }),
        ];

        PdfDecodeGuard.For(CvLimits.Default).Decisions.Values.Select(f => f.GetType()).Distinct()
            .OrderBy(t => t.Name, StringComparer.Ordinal)
            .ShouldBe(shipped.OrderBy(t => t.Name, StringComparer.Ordinal));
    }

    [Fact]
    public void AC2_I1_each_guarded_filter_keeps_pdfpigs_is_supported()
    {
        PdfDecodeGuard guard = PdfDecodeGuard.For(CvLimits.Default);
        foreach ((string name, IFilter decided) in guard.Decisions)
        {
            guard.GetNamedFilters([UglyToad.PdfPig.Tokens.NameToken.Create(name)]).Single().IsSupported.ShouldBe(decided.IsSupported, name);
        }
    }
}
