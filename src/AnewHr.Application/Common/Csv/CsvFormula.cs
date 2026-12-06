namespace AnewHr.Application.Common.Csv;

/// <summary>
/// The characters a spreadsheet may read as the start of a formula (OWASP CSV injection), the full-width forms included:
/// <c>= + - @</c>, tab, carriage return, <c>＝ ＋ － ＠</c>. One list for the writer and the reader (plan 0022, A-1): spec
/// 0021's export puts a <c>'</c> before a cell starting with one of them, and spec 0022's import removes exactly that one
/// apostrophe again and refuses a name or e-mail starting with one, so the two cannot drift apart.
/// </summary>
public static class CsvFormula
{
    /// <summary>The formula-leading characters, in the order spec 0021 lists them.</summary>
    public static readonly IReadOnlyList<char> Starts = ['=', '+', '-', '@', '\t', '\r', '＝', '＋', '－', '＠'];

    /// <summary>The apostrophe spec 0021's export writes before a formula-leading cell.</summary>
    public const char Guard = '\'';

    public static bool IsFormulaStart(char value) => Starts.Contains(value);

    /// <summary>Whether a spreadsheet could read the value as a formula: it starts with one of <see cref="Starts"/>.</summary>
    public static bool StartsWithFormula(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Length > 0 && IsFormulaStart(value[0]);
    }

    /// <summary>The value as spec 0021 writes it: a formula start gets a leading <see cref="Guard"/>; anything else is unchanged.</summary>
    public static string Guarded(string value) => StartsWithFormula(value) ? Guard + value : value;

    /// <summary>
    /// The value as it was before spec 0021's guard (spec 0022, Clarify, Formulas): one <see cref="Guard"/> directly before a
    /// formula start is removed; any other leading apostrophe is kept.
    /// </summary>
    public static string Unguarded(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Length > 1 && value[0] == Guard && IsFormulaStart(value[1]) ? value[1..] : value;
    }
}
