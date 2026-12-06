namespace AnewHr.Application.Common.Errors;

/// <summary>
/// An uploaded file is not kept (spec 0015, Requirement 2): nothing is stored or recorded, and the reason goes back as
/// a 400 with its code. The message is the code only: never the file, its name or its text.
/// </summary>
public sealed class FileRefusedException(string code) : Exception(code)
{
    /// <summary>The file has no bytes.</summary>
    public const string Empty = "cvs.empty";

    /// <summary>Over 5 MB.</summary>
    public const string TooLarge = "cvs.too-large";

    /// <summary>Not a PDF or DOCX by its content (DOC, RTF, ODT, TXT, an image, a program, a renamed file, …).</summary>
    public const string UnsupportedFormat = "cvs.unsupported-format";

    /// <summary>A Word document carrying macros.</summary>
    public const string Macros = "cvs.macros";

    /// <summary>A PDF over 20 pages.</summary>
    public const string TooManyPages = "cvs.too-many-pages";

    /// <summary>
    /// An encrypted PDF: one that needs a password to open, and one with only usage restrictions (an owner password) too —
    /// spec 0015 Revision 1: an encrypted stream cannot be measured before it is decrypted.
    /// </summary>
    public const string Protected = "cvs.protected";

    /// <summary>A damaged or truncated file.</summary>
    public const string Damaged = "cvs.damaged";

    /// <summary>A DOCX that unpacks past 25 MB, holds over 1,000 entries, or has an entry expanding over 100 times.</summary>
    public const string ArchiveLimits = "cvs.archive-limits";

    /// <summary>
    /// A PDF whose compressed streams inflate past 50 MB in total, or that holds more streams than the scan measures (fix
    /// round 2, VERIFY R2-F6: its own message, not the DOCX one).
    /// </summary>
    public const string PdfLimits = "cvs.pdf-limits";

    /// <summary>An XML part of the DOCX declares a document type.</summary>
    public const string DocumentType = "cvs.doctype";

    /// <summary>Reading took longer than the time limit.</summary>
    public const string TooSlow = "cvs.too-slow";

    /// <summary>The text read is over 100,000 characters.</summary>
    public const string TextTooLong = "cvs.text-too-long";

    public string Code { get; } = code;
}
