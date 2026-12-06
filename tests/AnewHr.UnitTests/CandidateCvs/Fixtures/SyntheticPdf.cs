using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace AnewHr.UnitTests.CandidateCvs.Fixtures;

/// <summary>One page of a synthetic PDF: lines of text, or a single image and no text (a scan).</summary>
public sealed record PdfPage(IReadOnlyList<string> Lines, bool ImageOnly = false)
{
    public static PdfPage Text(params string[] lines) => new(lines);

    public static PdfPage Scan() => new([], ImageOnly: true);
}

/// <summary>The standard security handler's passwords (revision 2, RC4 40-bit): an empty user password opens with restrictions only.</summary>
public sealed record PdfPasswords(string User, string Owner);

/// <summary>
/// Writes small, valid PDFs in the test itself (spec 0015, plan: fixtures made in code, synthetic persons only): Helvetica
/// with a WinAnsi encoding whose differences give the Turkish letters (<c>Ş ş Ğ ğ İ ı</c>) their glyph names, so a reader
/// maps every character back to Unicode; pages of lines or of one image; optionally encrypted (RC4, revision 2) and padded
/// with comment lines to an exact size. No font file, no external tool.
/// </summary>
public static class SyntheticPdf
{
    private static readonly (char Character, byte Code, string Glyph)[] Turkish =
    [
        ('Ş', 128, "Scedilla"), ('ş', 129, "scedilla"), ('Ğ', 130, "Gbreve"), ('ğ', 131, "gbreve"), ('İ', 132, "Idotaccent"), ('ı', 133, "dotlessi"),
        ('–', 150, "endash"), ('—', 151, "emdash"), ('·', 183, "periodcentered"), ('•', 149, "bullet"),
    ];

    private static readonly byte[] Padding =
    [
        0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41, 0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08,
        0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80, 0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A,
    ];

    /// <summary>A PDF of the given pages of text (one array of lines per page).</summary>
    public static byte[] Text(params string[][] pages) => Build([.. pages.Select(p => PdfPage.Text(p))]);

    /// <summary>A PDF of <paramref name="count"/> pages, each with a numbered line of text.</summary>
    public static byte[] Pages(int count) => Build([.. Enumerable.Range(1, count).Select(n => PdfPage.Text($"Synthetic page {n} of a test document with enough words to read."))]);

    public static byte[] Build(IReadOnlyList<PdfPage> pages, PdfPasswords? passwords = null, int padToBytes = 0)
    {
        byte[] unpadded = Write(pages, passwords, padding: 0);
        if (padToBytes <= unpadded.Length)
        {
            return unpadded;
        }

        // The startxref offset gains digits as the padding grows: correct the padding until the size is exact.
        int padding = padToBytes - unpadded.Length;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            byte[] padded = Write(pages, passwords, padding);
            if (padded.Length == padToBytes)
            {
                return padded;
            }

            padding += padToBytes - padded.Length;
        }

        throw new InvalidOperationException("Padding missed the size.");
    }

    private static byte[] Write(IReadOnlyList<PdfPage> pages, PdfPasswords? passwords, int padding)
    {
        byte[] id = MD5.HashData(Encoding.ASCII.GetBytes($"synthetic-{pages.Count}"));
        (byte[] Key, byte[] O, byte[] U, int P)? security = passwords is null ? null : Security(passwords, id);

        var objects = new SortedDictionary<int, byte[]>();
        const int catalog = 1, pagesObject = 2, font = 3, encrypt = 4;
        int next = 5;
        var kids = new List<int>();
        foreach (PdfPage page in pages)
        {
            int pageObject = next++, content = next++;
            int image = page.ImageOnly ? next++ : 0;
            kids.Add(pageObject);
            string resources = page.ImageOnly ? $"/XObject << /Im1 {image} 0 R >>" : $"/Font << /F1 {font} 0 R >>";
            objects[pageObject] = Ascii($"<< /Type /Page /Parent {pagesObject} 0 R /MediaBox [0 0 595 842] /Resources << {resources} >> /Contents {content} 0 R >>");
            byte[] stream = page.ImageOnly ? Ascii("q 400 0 0 500 90 200 cm /Im1 Do Q") : ContentOf(page.Lines);
            objects[content] = Stream(content, stream, string.Empty, security?.Key);
            if (page.ImageOnly)
            {
                byte[] pixels = [.. Enumerable.Range(0, 16 * 16).Select(i => (byte)(i * 7 % 256))];
                objects[image] = Stream(image, pixels, "/Type /XObject /Subtype /Image /Width 16 /Height 16 /ColorSpace /DeviceGray /BitsPerComponent 8 ", security?.Key);
            }
        }

        objects[catalog] = Ascii($"<< /Type /Catalog /Pages {pagesObject} 0 R >>");
        objects[pagesObject] = Ascii($"<< /Type /Pages /Kids [{string.Join(' ', kids.Select(k => $"{k} 0 R"))}] /Count {kids.Count} >>");
        string differences = string.Join(' ', Turkish.Select(t => $"{t.Code} /{t.Glyph}"));
        objects[font] = Ascii($"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding << /Type /Encoding /BaseEncoding /WinAnsiEncoding /Differences [{differences}] >> >>");
        if (security is { } s)
        {
            objects[encrypt] = Ascii($"<< /Filter /Standard /V 1 /R 2 /Length 40 /O <{Convert.ToHexString(s.O)}> /U <{Convert.ToHexString(s.U)}> /P {s.P} >>");
        }

        using var output = new MemoryStream();
        Write(output, Ascii("%PDF-1.4\n%"));
        Write(output, [0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']);
        WritePadding(output, padding);
        int size = objects.Keys.Max() + 1;
        long[] offsets = new long[size];
        foreach ((int number, byte[] body) in objects)
        {
            offsets[number] = output.Position;
            Write(output, Ascii($"{number} 0 obj\n"));
            Write(output, body);
            Write(output, Ascii("\nendobj\n"));
        }

        long xref = output.Position;
        var table = new StringBuilder($"xref\n0 {size}\n0000000000 65535 f \n");
        for (int number = 1; number < size; number++)
        {
            table.Append(objects.ContainsKey(number) ? $"{offsets[number]:D10} 00000 n \n" : "0000000000 65535 f \n");
        }

        string encryptEntry = security is null ? string.Empty : $" /Encrypt {encrypt} 0 R";
        table.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {size} /Root {catalog} 0 R{encryptEntry} /ID [<{Convert.ToHexString(id)}> <{Convert.ToHexString(id)}>] >>\nstartxref\n{xref}\n%%EOF\n");
        Write(output, Ascii(table.ToString()));
        return output.ToArray();
    }

    /// <summary>Lines from the top of the page, 14 points apart.</summary>
    private static byte[] ContentOf(IReadOnlyList<string> lines)
    {
        using var content = new MemoryStream();
        Write(content, Ascii("BT\n/F1 10 Tf\n14 TL\n40 800 Td\n"));
        foreach (string line in lines)
        {
            Write(content, [(byte)'(', .. Encode(line), .. Ascii(") Tj T*\n")]);
        }

        Write(content, Ascii("ET"));
        return content.ToArray();
    }

    private static byte[] Encode(string text)
    {
        var bytes = new List<byte>(text.Length);
        foreach (char c in text)
        {
            byte code = Turkish.FirstOrDefault(t => t.Character == c).Code is > 0 and var special ? special
                : c < 256 && c is not (>= (char)128 and < (char)160) ? (byte)c
                : throw new ArgumentException($"No glyph for U+{(int)c:X4} in the synthetic font.", nameof(text));
            if (code is (byte)'(' or (byte)')' or (byte)'\\')
            {
                bytes.Add((byte)'\\');
            }

            bytes.Add(code);
        }

        return [.. bytes];
    }

    private static byte[] Stream(int number, byte[] data, string dictionary, byte[]? key)
    {
        byte[] body = key is null ? data : Rc4(ObjectKey(key, number), data);
        return [.. Ascii($"<< {dictionary}/Length {body.Length} >>\nstream\n"), .. body, .. Ascii("\nendstream")];
    }

    private static void WritePadding(MemoryStream output, int padding)
    {
        // Comment lines: "%" + filler + "\n", the last one sized to land exactly.
        while (padding > 0)
        {
            int line = Math.Min(padding, 1000);
            byte[] comment = new byte[line];
            Array.Fill(comment, (byte)'x');
            comment[0] = (byte)'%';
            comment[^1] = (byte)'\n';
            if (line == 1)
            {
                comment[0] = (byte)'\n';
            }

            Write(output, comment);
            padding -= line;
        }
    }

    // ---- The standard security handler, revision 2 (RC4, 40-bit keys) ----

    private static (byte[] Key, byte[] O, byte[] U, int P) Security(PdfPasswords passwords, byte[] id)
    {
        const int permissions = unchecked((int)0xFFFFF0C0); // printing, copying and changing not allowed
        byte[] ownerKey = MD5.HashData(Pad(passwords.Owner))[..5];
        byte[] o = Rc4(ownerKey, Pad(passwords.User));
        byte[] input = [.. Pad(passwords.User), .. o, .. BitConverter.GetBytes(permissions), .. id];
        byte[] key = MD5.HashData(input)[..5];
        byte[] u = Rc4(key, Padding);
        return (key, o, u, permissions);
    }

    private static byte[] Pad(string password)
    {
        byte[] given = Encoding.Latin1.GetBytes(password);
        return [.. given.Take(32), .. Padding.Take(32 - Math.Min(32, given.Length))];
    }

    private static byte[] ObjectKey(byte[] key, int number) =>
        MD5.HashData([.. key, (byte)number, (byte)(number >> 8), (byte)(number >> 16), 0, 0])[..Math.Min(key.Length + 5, 16)];

    private static byte[] Rc4(byte[] key, byte[] data)
    {
        byte[] s = [.. Enumerable.Range(0, 256).Select(i => (byte)i)];
        for (int i = 0, j = 0; i < 256; i++)
        {
            j = (j + s[i] + key[i % key.Length]) & 0xFF;
            (s[i], s[j]) = (s[j], s[i]);
        }

        byte[] result = new byte[data.Length];
        for (int n = 0, i = 0, j = 0; n < data.Length; n++)
        {
            i = (i + 1) & 0xFF;
            j = (j + s[i]) & 0xFF;
            (s[i], s[j]) = (s[j], s[i]);
            result[n] = (byte)(data[n] ^ s[(s[i] + s[j]) & 0xFF]);
        }

        return result;
    }

    private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

    private static void Write(Stream stream, byte[] bytes) => stream.Write(bytes, 0, bytes.Length);
}
