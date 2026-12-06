using AnewHr.Application.Features.Candidates.Import;

namespace AnewHr.Application.Common.Errors;

/// <summary>
/// A candidate import refused whole (spec 0022, Requirement 4, AC-4, AC-5; plan 0022, A-8): nothing was created, no number
/// taken, nothing recorded. Either the file (a code, and its row where the rule names one), the position's capacity (the
/// places left), the missing confirmation, or the rows: every refused row and column, at most <see cref="MaxListed"/> of
/// them listed and the count of the rest. It never holds a value of the file: its parts are codes, numbers and enums.
/// </summary>
public sealed class ImportRefusedException : Exception
{
    /// <summary>One or more rows were refused: the list goes with it.</summary>
    public const string RowsRefused = "import.rows-refused";

    /// <summary>The position would hold more than 500 applications after the import.</summary>
    public const string TooManyApplications = "import.too-many-applications";

    /// <summary>The person did not confirm that the people applied and that each row's consent and retention are as recorded.</summary>
    public const string NotConfirmed = "import.not-confirmed";

    /// <summary>The request's form itself could not be read (a malformed multipart body; never sent by the web app): no row to name.</summary>
    public const string FormUnreadable = "import.form-unreadable";

    /// <summary>The refusal list holds at most this many lines (spec 0022, Clarify, All or nothing).</summary>
    public const int MaxListed = 100;

    private ImportRefusedException(string code, int? row, IReadOnlyList<ImportRefusal> refused, int more, int? placesLeft)
        : base(code)
    {
        Code = code;
        Row = row;
        Refused = refused;
        More = more;
        PlacesLeft = placesLeft;
    }

    public string Code { get; }

    /// <summary>The row a file refusal names (a damaged quote, a field too long); none otherwise.</summary>
    public int? Row { get; }

    /// <summary>The first <see cref="MaxListed"/> refused rows and columns, in row and column order.</summary>
    public IReadOnlyList<ImportRefusal> Refused { get; }

    /// <summary>How many refusals were not listed.</summary>
    public int More { get; }

    /// <summary>For <see cref="TooManyApplications"/>: how many applications the position can still take.</summary>
    public int? PlacesLeft { get; }

    /// <summary>A whole file or request refused with one reason.</summary>
    public static ImportRefusedException File(string code, int? row = null) => new(code, row, [], 0, null);

    /// <summary>The position cannot take every row: <paramref name="placesLeft"/> applications fit.</summary>
    public static ImportRefusedException Capacity(int placesLeft) => new(TooManyApplications, null, [], 0, Math.Max(0, placesLeft));

    /// <summary>Every refused row and column; the first <see cref="MaxListed"/> are kept.</summary>
    public static ImportRefusedException Rows(IReadOnlyList<ImportRefusal> refusals)
    {
        ArgumentNullException.ThrowIfNull(refusals);
        if (refusals.Count == 0)
        {
            throw new ArgumentException("A rows refusal names at least one row.", nameof(refusals));
        }

        return new(RowsRefused, null, [.. refusals.Take(MaxListed)], Math.Max(0, refusals.Count - MaxListed), null);
    }

    /// <summary>The lines the answer lists (for the log: a count, never a value).</summary>
    public int Lines => Refused.Count + More;
}
