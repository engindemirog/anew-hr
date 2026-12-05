using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace AnewHr.UnitTests.CandidateCvs.Fixtures;

/// <summary>What a synthetic Word document holds; every part is optional.</summary>
public sealed record DocxContent
{
    public IReadOnlyList<string> Paragraphs { get; init; } = [];

    /// <summary>Rows of cells, after the paragraphs.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Table { get; init; } = [];

    /// <summary>Paragraphs after the tables.</summary>
    public IReadOnlyList<string> TrailingParagraphs { get; init; } = [];

    /// <summary>Rows of cells each holding several paragraphs (a layout table: a sidebar beside the main column).</summary>
    public IReadOnlyList<IReadOnlyList<IReadOnlyList<string>>> LayoutTable { get; init; } = [];

    /// <summary>Further relationships of the document part: (type, target, external).</summary>
    public IReadOnlyList<(string Type, string Target, bool External)> Relationships { get; init; } = [];

    /// <summary>A text box (written as Word does: a drawing with a VML fallback holding the same text).</summary>
    public string? TextBox { get; init; }

    public string? Header { get; init; }

    public string? Footer { get; init; }

    /// <summary>A paragraph holding a picture and no text (a scanned CV pasted into Word).</summary>
    public bool ImageOnly { get; init; }

    /// <summary>The main part's content type; a macro-enabled one makes a .docm.</summary>
    public string MainContentType { get; init; } = SyntheticDocx.DocumentContentType;

    /// <summary>Adds <c>word/vbaProject.bin</c>, as a macro-enabled document carries.</summary>
    public bool VbaProject { get; init; }

    /// <summary>A document type declaration at the top of <c>word/document.xml</c>, with an external entity.</summary>
    public bool DocumentType { get; init; }

    /// <summary>Further content type overrides: (part name, content type) (spec 0015, fix round 2, review L-3).</summary>
    public IReadOnlyList<(string PartName, string ContentType)> ContentTypeOverrides { get; init; } = [];

    /// <summary>Further archive entries (name → bytes), stored with deflate.</summary>
    public IReadOnlyList<(string Name, byte[] Content)> Extra { get; init; } = [];
}

/// <summary>
/// Builds Word documents in the test itself with the zip reader's own writer (spec 0015, plan: fixtures made in code):
/// content types, relationships, the document part, a header and a footer — and the hostile shapes (bombs, many entries,
/// a document type, macros) the reader must refuse.
/// </summary>
public static class SyntheticDocx
{
    public const string DocumentContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";
    public const string MacroContentType = "application/vnd.ms-word.document.macroEnabled.main+xml";

    private const string Namespaces =
        "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" "
        + "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" "
        + "xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" "
        + "xmlns:wps=\"http://schemas.microsoft.com/office/word/2010/wordprocessingShape\" "
        + "xmlns:wp=\"http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing\" "
        + "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" "
        + "xmlns:pic=\"http://schemas.openxmlformats.org/drawingml/2006/picture\" "
        + "xmlns:v=\"urn:schemas-microsoft-com:vml\" mc:Ignorable=\"wps\"";

    public static byte[] Paragraphs(params string[] paragraphs) => Build(new DocxContent { Paragraphs = paragraphs });

    public static byte[] Build(DocxContent content)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(archive, "[Content_Types].xml", ContentTypes(content));
            Add(archive, "_rels/.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>""");
            Add(archive, "word/_rels/document.xml.rels", DocumentRelationships(content));
            Add(archive, "word/document.xml", Document(content));
            if (content.Header is not null)
            {
                Add(archive, "word/header1.xml", $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:hdr {Namespaces}>{Paragraph(content.Header)}</w:hdr>""");
            }

            if (content.Footer is not null)
            {
                Add(archive, "word/footer1.xml", $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:ftr {Namespaces}>{Paragraph(content.Footer)}</w:ftr>""");
            }

            if (content.ImageOnly)
            {
                Add(archive, "word/media/image1.png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Enumerable.Range(0, 64).Select(i => (byte)i)]);
            }

            if (content.VbaProject)
            {
                Add(archive, "word/vbaProject.bin", [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, .. new byte[64]]);
            }

            foreach ((string name, byte[] bytes) in content.Extra)
            {
                Add(archive, name, bytes);
            }
        }

        return output.ToArray();
    }

    /// <summary>
    /// The same archive with every declared unpacked size (local headers and central directory) set to
    /// <paramref name="declared"/>: a bomb that lies about its size, so only counting the real bytes catches it.
    /// </summary>
    public static byte[] WithDeclaredSizes(byte[] archive, uint declared)
    {
        byte[] patched = (byte[])archive.Clone();
        for (int i = 0; i + 30 <= patched.Length; i++)
        {
            uint signature = BitConverter.ToUInt32(patched, i);
            if (signature == 0x04034b50)
            {
                BitConverter.GetBytes(declared).CopyTo(patched, i + 22);
            }
            else if (signature == 0x02014b50 && i + 46 <= patched.Length)
            {
                BitConverter.GetBytes(declared).CopyTo(patched, i + 24);
            }
        }

        return patched;
    }

    /// <summary>Bytes that deflate about 40 times: one varying byte in every 64, the rest zero.</summary>
    public static byte[] Compressible(int length, int seed)
    {
        var random = new Random(seed);
        byte[] bytes = new byte[length];
        for (int i = 0; i < length; i += 64)
        {
            bytes[i] = (byte)random.Next(1, 256);
        }

        return bytes;
    }

    private static string DocumentRelationships(DocxContent content)
    {
        var rels = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rIdH" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/header" Target="header1.xml"/><Relationship Id="rIdF" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/footer" Target="footer1.xml"/><Relationship Id="rIdI" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image" Target="media/image1.png"/>""");
        int n = 0;
        foreach ((string type, string target, bool external) in content.Relationships)
        {
            string mode = external ? " TargetMode=\"External\"" : string.Empty;
            rels.Append(CultureInfo.InvariantCulture, $"<Relationship Id=\"rIdX{n++}\" Type=\"{SecurityElement.Escape(type)}\" Target=\"{SecurityElement.Escape(target)}\"{mode}/>");
        }

        return rels.Append("</Relationships>").ToString();
    }

    private static string ContentTypes(DocxContent content)
    {
        var types = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Default Extension="png" ContentType="image/png"/>""");
        types.Append($"""<Override PartName="/word/document.xml" ContentType="{content.MainContentType}"/>""");
        types.Append("""<Override PartName="/word/header1.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.header+xml"/>""");
        types.Append("""<Override PartName="/word/footer1.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.footer+xml"/>""");
        foreach ((string part, string type) in content.ContentTypeOverrides)
        {
            types.Append(CultureInfo.InvariantCulture, $"""<Override PartName="{part}" ContentType="{type}"/>""");
        }

        if (content.VbaProject)
        {
            types.Append("""<Default Extension="bin" ContentType="application/vnd.ms-office.vbaProject"/>""");
        }

        return types.Append("</Types>").ToString();
    }

    private static string Document(DocxContent content)
    {
        var body = new StringBuilder();
        foreach (string paragraph in content.Paragraphs)
        {
            body.Append(Paragraph(paragraph));
        }

        if (content.Table.Count > 0)
        {
            body.Append("<w:tbl>");
            foreach (IReadOnlyList<string> row in content.Table)
            {
                body.Append("<w:tr>");
                foreach (string cell in row)
                {
                    body.Append("<w:tc>").Append(Paragraph(cell)).Append("</w:tc>");
                }

                body.Append("</w:tr>");
            }

            body.Append("</w:tbl>");
        }

        if (content.LayoutTable.Count > 0)
        {
            body.Append("<w:tbl>");
            foreach (IReadOnlyList<IReadOnlyList<string>> row in content.LayoutTable)
            {
                body.Append("<w:tr>");
                foreach (IReadOnlyList<string> cell in row)
                {
                    body.Append("<w:tc>");
                    foreach (string paragraph in cell)
                    {
                        body.Append(Paragraph(paragraph));
                    }

                    body.Append("</w:tc>");
                }

                body.Append("</w:tr>");
            }

            body.Append("</w:tbl>");
        }

        foreach (string paragraph in content.TrailingParagraphs)
        {
            body.Append(Paragraph(paragraph));
        }

        if (content.TextBox is { } box)
        {
            string inner = $"<w:txbxContent>{Paragraph(box)}</w:txbxContent>";
            body.Append($"<w:p><w:r><mc:AlternateContent><mc:Choice Requires=\"wps\"><w:drawing><wp:anchor><a:graphic><a:graphicData><wps:wsp><wps:txbx>{inner}</wps:txbx></wps:wsp></a:graphicData></a:graphic></wp:anchor></w:drawing></mc:Choice><mc:Fallback><w:pict><v:shape><v:textbox>{inner}</v:textbox></v:shape></w:pict></mc:Fallback></mc:AlternateContent></w:r></w:p>");
        }

        if (content.ImageOnly)
        {
            body.Append("<w:p><w:r><w:drawing><wp:inline><a:graphic><a:graphicData><pic:pic><pic:blipFill><a:blip r:embed=\"rIdI\"/></pic:blipFill></pic:pic></a:graphicData></a:graphic></wp:inline></w:drawing></w:r></w:p>");
        }

        string sections = "<w:sectPr><w:headerReference w:type=\"default\" r:id=\"rIdH\"/><w:footerReference w:type=\"default\" r:id=\"rIdF\"/></w:sectPr>";
        string doctype = content.DocumentType ? """<!DOCTYPE w:document [ <!ENTITY ext SYSTEM "http://localhost:9/never-fetched"> ]>""" : string.Empty;
        return $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>{doctype}<w:document {Namespaces}><w:body>{body}{sections}</w:body></w:document>""";
    }

    /// <summary>One paragraph; a tab and a line break inside the text become Word's own elements.</summary>
    private static string Paragraph(string text)
    {
        var runs = new StringBuilder("<w:p><w:r>");
        string[] lines = text.Split('\n');
        for (int l = 0; l < lines.Length; l++)
        {
            if (l > 0)
            {
                runs.Append("<w:br/>");
            }

            string[] cells = lines[l].Split('\t');
            for (int c = 0; c < cells.Length; c++)
            {
                if (c > 0)
                {
                    runs.Append("<w:tab/>");
                }

                runs.Append("<w:t xml:space=\"preserve\">").Append(SecurityElement.Escape(cells[c])).Append("</w:t>");
            }
        }

        return runs.Append("</w:r></w:p>").ToString();
    }

    private static void Add(ZipArchive archive, string name, string text) => Add(archive, name, Encoding.UTF8.GetBytes(text));

    private static void Add(ZipArchive archive, string name, byte[] bytes)
    {
        ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        using Stream stream = entry.Open();
        stream.Write(bytes, 0, bytes.Length);
    }
}
