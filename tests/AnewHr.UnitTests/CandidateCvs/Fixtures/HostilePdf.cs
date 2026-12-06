using System.IO.Compression;
using System.Text;

namespace AnewHr.UnitTests.CandidateCvs.Fixtures;

/// <summary>One-page PDFs with a chosen content stream, an image or an extra page entry (synthetic, built in the test).</summary>
public static class HostilePdf
{
    public static byte[] Zlib(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    public static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            deflate.Write(data);
        }

        return output.ToArray();
    }

    public static byte[] WithContent(byte[] content, string filter) => Build(content, filter, pageEntry: null, image: null);

    public static byte[] WithImage(byte[] flateImage) =>
        Build(Encoding.ASCII.GetBytes("BT /F1 10 Tf 40 800 Td (A synthetic page with one picture on it and words) Tj ET q 100 0 0 100 50 50 cm /Im1 Do Q"), filter: string.Empty, pageEntry: null, image: flateImage);

    /// <summary>A page drawing one image XObject with the given dictionary entries (fix round 3: an image filter on the text path).</summary>
    public static byte[] WithImage(byte[] data, string imageEntries) =>
        Build("q 595 0 0 842 0 0 cm /Im1 Do Q"u8.ToArray(), filter: string.Empty, pageEntry: null, image: data, imageEntries: imageEntries);

    public static byte[] WithPageEntry(string value) =>
        Build(Encoding.ASCII.GetBytes("BT /F1 10 Tf 40 800 Td (A synthetic page whose dictionary nests an entry) Tj ET"), filter: string.Empty, pageEntry: value, image: null);

    /// <summary>
    /// A content stream with the given dictionary entries (written as given, before <c>/Length</c>; a whole dictionary when
    /// they start with <c>&lt;&lt;</c>), the given line end after the <c>stream</c> keyword, and extra objects numbered
    /// from 6 (spec 0015, fix round 2, review M-1).
    /// </summary>
    public static byte[] WithStream(byte[] content, string dictionary, string lineEnd = "\n", params string[] extraObjects) =>
        Build(content, dictionary, pageEntry: null, image: null, lineEnd, extraObjects);

    private static byte[] Build(byte[] content, string filter, string? pageEntry, byte[]? image, string lineEnd = "\n", IReadOnlyList<string>? extraObjects = null, string imageEntries = "/Width 4096 /Height 4096 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /FlateDecode")
    {
        string resources = image is null ? "/Font << /F1 5 0 R >>" : "/Font << /F1 5 0 R >> /XObject << /Im1 6 0 R >>";
        var objects = new List<byte[]>
        {
            Ascii("<< /Type /Catalog /Pages 2 0 R >>"),
            Ascii("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            Ascii($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << {resources} >> /Contents 4 0 R{(pageEntry is null ? string.Empty : " /X " + pageEntry)} >>"),
            Join(Ascii(filter.StartsWith("<<", StringComparison.Ordinal) ? filter : $"<< {filter} /Length {content.Length} >>"), Ascii($"\nstream{lineEnd}"), content, Ascii("\nendstream")),
            Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
        };
        if (image is not null)
        {
            objects.Add(Join(Ascii($"<< /Type /XObject /Subtype /Image {imageEntries} /Length {image.Length} >>\nstream\n"), image, Ascii("\nendstream")));
        }

        foreach (string extra in extraObjects ?? [])
        {
            objects.Add(Ascii(extra));
        }

        using var output = new MemoryStream();
        output.Write(Ascii("%PDF-1.4\n"));
        var offsets = new List<long>();
        for (int i = 0; i < objects.Count; i++)
        {
            offsets.Add(output.Position);
            output.Write(Ascii($"{i + 1} 0 obj\n"));
            output.Write(objects[i]);
            output.Write(Ascii("\nendobj\n"));
        }

        long xref = output.Position;
        var table = new StringBuilder($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (long offset in offsets)
        {
            table.Append($"{offset:D10} 00000 n \n");
        }

        table.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        output.Write(Ascii(table.ToString()));
        return output.ToArray();
    }

    public static byte[] Spaces(long count)
    {
        byte[] bytes = new byte[count];
        Array.Fill(bytes, (byte)' ');
        return bytes;
    }

    private static byte[] Ascii(string text) => Encoding.Latin1.GetBytes(text);

    private static byte[] Join(params byte[][] parts) => [.. parts.SelectMany(p => p)];
}
