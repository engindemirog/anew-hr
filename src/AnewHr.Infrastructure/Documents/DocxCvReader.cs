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
/// no entity is expanded or fetched. A macro-carrying document is refused. Only <c>word/document.xml</c> is read: its
/// paragraphs, tables and text boxes, never headers, footers, comments or embedded objects; images are never read.
/// </summary>
internal static class DocxCvReader
{
    private const string WordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string MarkupCompatibilityNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string ContentTypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string DocumentContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";
    private const string TemplateContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.template.main+xml";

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
            if (archive.Entries.Any(e => e.FullName.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase)))
            {
                throw new FileRefusedException(FileRefusedException.Macros);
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
        long entryLimit = Math.Max(entry.CompressedLength, 1) * budget.Limits.MaxExpansionRatio;
        using Stream stream = entry.Open();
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
            if (type is not null && type.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase))
            {
                throw new FileRefusedException(FileRefusedException.Macros);
            }

            if (reader.LocalName == "Override" && type is DocumentContentType or TemplateContentType)
            {
                main = reader.GetAttribute("PartName");
            }
        }

        return main ?? throw new FileRefusedException(FileRefusedException.UnsupportedFormat);
    }

    /// <summary>One line per paragraph, in document order; a tab as <c>\t</c>, a line break as a new line.</summary>
    private static string Paragraphs(byte[] document, CvReadDeadline deadline)
    {
        var lines = new List<string>();
        var open = new Stack<StringBuilder>();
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
                    lines.Add(string.Empty);
                    break;
                case (XmlNodeType.Element, "p"):
                    open.Push(new StringBuilder());
                    break;
                case (XmlNodeType.EndElement, "p") when open.Count > 0:
                    lines.Add(open.Pop().ToString());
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
    private sealed class UnpackBudget(CvLimits limits)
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
