namespace AnewHr.Application.Features.Candidates.Import;

/// <summary>
/// The e-mail as an import compares it for duplicates (spec 0022, Clarify, Duplicates; plan 0022, fix round 1): the
/// ASCII letters A–Z folded to a–z, every other character exactly as written. One rule for the file-internal check, the
/// match against the organization's candidates and the expression index: PostgreSQL's <c>lower(email COLLATE "C")</c>
/// folds exactly these letters whatever the database's locale, so both sides compute the same key by construction.
/// Rejected: <see cref="string.ToLowerInvariant()"/> on one side and <c>lower(email)</c> on the other — they disagree on
/// <c>İ</c> (U+0130), so a byte-identical re-import was not caught (VERIFY round 1, F-1; Known traps). Residual: a
/// stored <c>İLKER@…</c> and a file's <c>ilker@…</c> are different keys.
/// </summary>
public static class EmailKey
{
    public static string Of(string email)
    {
        ArgumentNullException.ThrowIfNull(email);
        return string.Create(email.Length, email, static (key, source) =>
        {
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];
                key[i] = c is >= 'A' and <= 'Z' ? (char)(c + ('a' - 'A')) : c;
            }
        });
    }
}
