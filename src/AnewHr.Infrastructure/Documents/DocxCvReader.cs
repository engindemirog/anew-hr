using System.IO.Compression;
using System.Text;
using System.Xml;
using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Errors;

namespace AnewHr.Infrastructure.Documents;

/// <summary>
/// The text of a DOCX CV in paragraph order (spec 0015, Clarify, Extraction), with the .NET base library only. The
/// archive is checked before any part is read — at most 1,000 entries, 25 MB unpacked by the sizes it declares — and
/// every byte actually unpacked is counted again while streaming (declared sizes can lie): past 25 MB in total, or past
/// 100 times an entry's packed size, the file is refused. XML is read with document types prohibited and no resolver, so
/// no entity is expanded or fetched. A macro-carrying document is refused, and so is one with ActiveX (a part under
/// <c>word/activeX/</c>, an ActiveX content type or a control relationship) or with any relationship to something outside
/// the file other than a hyperlink (Word would fetch a template, an object, a picture, a frame…; review L-3 of round 2).
/// Only <c>word/document.xml</c> is read: its paragraphs, tables and text boxes, never headers, footers, comments or
/// embedded objects; images are never read.
/// </summary>
internal static class DocxCvReader
{
    private const string WordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string MarkupCompatibilityNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string ContentTypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string DocumentContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>The one relationship type that may point outside the file: a hyperlink, which Word only follows when clicked.</summary>
    private const string HyperlinkType = "/hyperlink";

    /// <summary>A relationship to an ActiveX control, wherever its part lies.</summary>
    private const string ControlType = "/control";

    /// <summary>The paragraphs of a Word document; a zip archive that is not one is refused (its limits are checked first).</summary>
    public static IReadOnlyList<CvSection> Read(byte[] file, CvLimits limits, CvReadDeadline deadline)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(file, writable: false), ZipArchiveMode.Read);
            var budget = new UnpackBudget(limits);
            CheckDeclared(archive, limits);

            ZipArchiveEntry types = archive.GetEntry("[Content_Types].xml") ?? throw new FileRefusedException(FileRefusedException.UnsupportedFormat);
            string mainPart = MainPart(Unpack(types, budget), deadline);
            if (archive.Entries.Any(e => e.FullName.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase)
                || e.FullName.StartsWith("word/activeX/", StringComparison.OrdinalIgnoreCase)))
            {
                throw new FileRefusedException(FileRefusedException.Macros);
            }

            foreach (ZipArchiveEntry relationships in archive.Entries.Where(e => e.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)))
            {
                RefuseExternalActiveContent(Unpack(relationships, budget), deadline);
            }

            ZipArchiveEntry document = archive.GetEntry(mainPart.TrimStart('/')) ?? throw new FileRefusedException(FileRefusedException.Damaged);
            return [new CvSection(1, Paragraphs(Unpack(document, budget), deadline))];
        }
        catch (InvalidDataException)
        {
            // Not a readable zip archive (truncated, a damaged entry, a declared size that does not hold).
            throw new FileRefusedException(FileRefusedException.Damaged);
        }
    }

    private static void CheckDeclared(ZipArchive archive, CvLimits limits)
    {
        if (archive.Entries.Count > limits.MaxArchiveEntries)
        {
            throw new FileRefusedException(FileRefusedException.ArchiveLimits);
        }

        long declared = 0;
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            declared += entry.Length;
            if (declared > limits.MaxUnpackedBytes || entry.Length > (Math.Max(entry.CompressedLength, 1) * limits.MaxExpansionRatio))
            {
                throw new FileRefusedException(FileRefusedException.ArchiveLimits);
            }
        }
    }

    /// <summary>The entry's bytes, unpacked under the budget: the real expansion is counted, not the declared one.</summary>
    private static byte[] Unpack(ZipArchiveEntry entry, UnpackBudget budget)
    {
        using Stream stream = entry.Open();
        return ReadCounted(stream, Math.Max(entry.CompressedLength, 1) * budget.Limits.MaxExpansionRatio, budget);
    }

    /// <summary>
    /// Copies an unpacking stream while counting what really comes out: past <paramref name=entryLimit/> for the entry,
    /// or past the archive's budget, the file is refused. .NET's own reader stops an entry at its declared size (measured
    /// in fix round 1, VERIFY F8), so a header that lies low gives a truncated, damaged part; this count does not rely on
    /// that and is proven on a stream that does not stop.
    /// </summary>
    internal static byte[] ReadCounted(Stream stream, long entryLimit, UnpackBudget budget)
    {
        using var output = new MemoryStream();
        byte[] buffer = new byte[81920];
        long entryBytes = 0;
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            entryBytes += read;
            budget.Spend(read);
            if (entryBytes > entryLimit)
            {
                throw new FileRefusedException(FileRefusedException.ArchiveLimits);
            }

            output.Write(buffer, 0, read);
        }

        return output.ToArray();
    }

    /// <summary>The main document part named in the content types; a macro-enabled main part is refused, anything else is not a DOCX.</summary>
    private static string MainPart(byte[] contentTypes, CvReadDeadline deadline)
    {
        string? main = null;
        using XmlReader reader = SafeReader(contentTypes);
        while (Next(reader, deadline))
        {
            if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != ContentTypesNamespace)
            {
                continue;
            }

            string? type = reader.GetAttribute("ContentType");
            if (type is not null && (type.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase) || type.Contains("activeX", StringComparison.OrdinalIgnoreCase)))
            {
                throw new FileRefusedException(FileRefusedException.Macros);
            }

            if (reader.LocalName == "Override" && type is DocumentContentType)
            {
                main = reader.GetAttribute("PartName");
            }
        }

        return main ?? throw new FileRefusedException(FileRefusedException.UnsupportedFormat);
    }

    /// <summary>
    /// A relationship to anything outside the file but a hyperlink — an attached template, an OLE object, a sub-document, a
    /// frame, a chunk, a picture, a font (reviews L-2 and L-3) — is refused like macros, and so is a control relationship
    /// (ActiveX): Word would fetch it, or run what it brings, on opening.
    /// </summary>
    private static void RefuseExternalActiveContent(byte[] relationships, CvReadDeadline deadline)
    {
        using XmlReader reader = SafeReader(relationships);
        while (Next(reader, deadline))
        {
            if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != RelationshipsNamespace || reader.LocalName != "Relationship")
            {
                continue;
            }

            string type = reader.GetAttribute("Type") ?? string.Empty;
            bool external = string.Equals(reader.GetAttribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase);
            if (type.EndsWith(ControlType, StringComparison.OrdinalIgnoreCase)
                || (external && !type.EndsWith(HyperlinkType, StringComparison.OrdinalIgnoreCase)))
            {
                throw new FileRefusedException(FileRefusedException.Macros);
            }
        }
    }

    /// <summary>
    /// One line per paragraph, in document order; a tab as <c>\t</c>, a line break as a new line. A table row whose cells
    /// each hold at most one line is one line, its cells joined by <c>\t</c> (a label and its value stay together, spec
    /// 0015 fix round 1, review H-1); a row with a cell of several lines (a layout table: a sidebar beside the main
    /// column) gives each cell's lines in turn. A text box's paragraphs are lines of their own.
    /// </summary>
    private static string Paragraphs(byte[] document, CvReadDeadline deadline)
    {
        var lines = new List<string>();
        var open = new Stack<StringBuilder>();
        var containers = new Stack<Container>();
        bool inText = false;
        using XmlReader reader = SafeReader(document);
        while (Next(reader, deadline))
        {
            while (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == MarkupCompatibilityNamespace && reader.LocalName == "Fallback")
            {
                // The same content as its mc:Choice, for older readers: reading it too would double every text box.
                reader.Skip();
            }

            if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace)
            {
                if (inText && open.Count > 0)
                {
                    open.Peek().Append(reader.Value);
                }

                continue;
            }

            if (reader.NamespaceURI != WordNamespace)
            {
                continue;
            }

            switch (reader.NodeType, reader.LocalName)
            {
                case (XmlNodeType.Element, "p") when reader.IsEmptyElement:
                    Emit(lines, containers, string.Empty);
                    break;
                case (XmlNodeType.Element, "p"):
                    open.Push(new StringBuilder());
                    break;
                case (XmlNodeType.EndElement, "p") when open.Count > 0:
                    Emit(lines, containers, open.Pop().ToString());
                    break;
                case (XmlNodeType.Element, "tr" or "tc" or "txbxContent") when !reader.IsEmptyElement:
                    containers.Push(new Container(reader.LocalName));
                    break;
                case (XmlNodeType.EndElement, "tc") when containers.TryPeek(out Container? cell) && cell.Kind == "tc":
                    containers.Pop();
                    if (containers.TryPeek(out Container? owner) && owner.Kind == "tr")
                    {
                        owner.Cells.Add(cell.Lines);
                    }

                    break;
                case (XmlNodeType.EndElement, "tr") when containers.TryPeek(out Container? row) && row.Kind == "tr":
                    containers.Pop();
                    foreach (string line in RowLines(row.Cells))
                    {
                        Emit(lines, containers, line);
                    }

                    break;
                case (XmlNodeType.EndElement, "txbxContent") when containers.TryPeek(out Container? box) && box.Kind == "txbxContent":
                    containers.Pop();
                    break;
                case (XmlNodeType.Element, "t"):
                    inText = !reader.IsEmptyElement;
                    break;
                case (XmlNodeType.EndElement, "t"):
                    inText = false;
                    break;
                case (XmlNodeType.Element, "tab") when open.Count > 0:
                    open.Peek().Append('\t');
                    break;
                case (XmlNodeType.Element, "br" or "cr") when open.Count > 0:
                    open.Peek().Append('\n');
                    break;
            }
        }

        return string.Join('\n', lines).TrimEnd('\n');
    }

    /// <summary>A paragraph's text goes to the innermost table cell it is in, or to the lines (a text box's too).</summary>
    private static void Emit(List<string> lines, Stack<Container> containers, string text)
    {
        if (containers.TryPeek(out Container? inner) && inner.Kind == "tc")
        {
            inner.Lines.AddRange(text.Split('\n'));
        }
        else
        {
            lines.Add(text);
        }
    }

    private static IEnumerable<string> RowLines(List<List<string>> cells)
    {
        List<List<string>> filled = [.. cells.Select(c => c.Where(l => l.Trim().Length > 0).ToList())];
        return filled.All(c => c.Count <= 1)
            ? [string.Join('\t', filled.Select(c => c.Count == 0 ? string.Empty : c[0].Replace('\t', ' ')))]
            : cells.SelectMany(c => c);
    }

    /// <summary>A table row, a table cell or a text box being read, with what it has collected.</summary>
    private sealed class Container(string kind)
    {
        public string Kind { get; } = kind;

        public List<string> Lines { get; } = [];

        public List<List<string>> Cells { get; } = [];
    }

    private static bool Next(XmlReader reader, CvReadDeadline deadline)
    {
        deadline.Check();
        try
        {
            return reader.Read();
        }
        catch (XmlException)
        {
            throw new FileRefusedException(FileRefusedException.Damaged);
        }
    }

    /// <summary>
    /// A part that declares a document type is refused before it is parsed (the reader would refuse it too, as
    /// <see cref="DtdProcessing.Prohibit"/>), in UTF-8 and in UTF-16 of either byte order.
    /// </summary>
    private static void RefuseDocumentType(byte[] xml)
    {
        ReadOnlySpan<byte> bytes = xml;
        if (bytes.IndexOf("<!DOCTYPE"u8) >= 0
            || bytes.IndexOf(Encoding.Unicode.GetBytes("<!DOCTYPE")) >= 0
            || bytes.IndexOf(Encoding.BigEndianUnicode.GetBytes("<!DOCTYPE")) >= 0)
        {
            throw new FileRefusedException(FileRefusedException.DocumentType);
        }
    }

    private static XmlReader SafeReader(byte[] xml)
    {
        RefuseDocumentType(xml);
        return XmlReader.Create(new MemoryStream(xml, writable: false), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            CloseInput = true,
        });
    }

    /// <summary>The bytes unpacked so far across the archive; past the limit the file is refused.</summary>
    internal sealed class UnpackBudget(CvLimits limits)
    {
        private long _spent;

        public CvLimits Limits { get; } = limits;

        public void Spend(int bytes)
        {
            _spent += bytes;
            if (_spent > Limits.MaxUnpackedBytes)
            {
                throw new FileRefusedException(FileRefusedException.ArchiveLimits);
            }
        }
    }
}
