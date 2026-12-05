namespace AnewHr.UnitTests.CandidateCvs.Fixtures;

/// <summary>
/// The shapes VERIFY round 1 found left in clear (spec 0015, fix round 1: review H-1, VERIFY F2 and F3), as synthetic CVs in
/// Turkish and English, PDF and DOCX: a personal-details table, labels above their values, rows aligned with spaces only,
/// labels without a separator, unlabelled national ids and birth dates, name variants, handles without <c>@</c>, a
/// name-bearing domain under a two-part ending and a phone split across a line. Every person, number and place is
/// invented; the Turkish national id <c>10000000146</c> is a checksum-valid test number, not anyone's.
/// </summary>
public static class SyntheticLeakCvs
{
    /// <summary>A checksum-valid Turkish national id made for tests (eleven digits, first not 0).</summary>
    public const string NationalId = "10000000146";

    // ---- Turkish ----

    /// <summary>A Turkish PDF: the joined name, an unlabelled header line, labels without a separator, a split phone.</summary>
    public static readonly string[] TurkishPdfPage =
    [
        "AYŞENUR YILMAZ",
        "Kıdemli Muhasebe Uzmanı",
        $"01.02.1990 · Kadıköy / İstanbul · TCKN {NationalId}",
        "Instagram: aysenur.y",
        "Baba Adı: Kemal · Anne Adı: Sevgi",
        "Sigara kullanımı: Hayır",
        "A Y Ş E  Y I L M A Z",
        "DENEYİM",
        "Mavi Liman Lojistik A.Ş. – Kıdemli Muhasebe Uzmanı (03.2019 – Günümüz)",
        "Aylık kapanış süresini 5 günden 3 güne indirdim.",
        "REFERANSLAR",
        "Referans telefonu: 0 532 987 65",
        "43",
    ];

    /// <summary>A Turkish PDF sidebar: each label on its own line, its value on the next (label above value).</summary>
    public static readonly string[] TurkishSidebarPage =
    [
        "Doğum Tarihi",
        "01.02.1990",
        "Doğum Yeri",
        "Trabzon",
        "Cinsiyet",
        "Kadın",
        "Medeni Hali",
        "Evli",
        "Askerlik Durumu",
        "Muaf",
        "Uyruk",
        "T.C.",
        "DENEYİM",
        "Mavi Liman Lojistik A.Ş. – Kıdemli Muhasebe Uzmanı (03.2019 – Günümüz)",
    ];

    /// <summary>A Turkish PDF table read as rows aligned with spaces only: no colon, no tab.</summary>
    public static readonly string[] TurkishSpacedRowsPage =
    [
        "DENEYİM",
        "Mavi Liman Lojistik A.Ş. – Kıdemli Muhasebe Uzmanı (03.2019 – Günümüz)",
        "BİLGİLER",
        "Cinsiyet      Kadın",
        "Medeni Durumu   Bekar",
        "Doğ. Tarihi   01.02.1990",
        "D.Tarihi 01.02.1990",
        "Yaşı 34",
        "Kimlik Numarası   " + NationalId,
        "T.C. Kimlik Numarası " + NationalId,
        "TC " + NationalId,
        "Ehliyet       B",
        "Sürücü Belgesi   B sınıfı",
        "Kan Grubu     A Rh+",
        "Din   Belirtilmedi",
        "Sağlık   İyi",
        "Engellilik   Yok",
        "Askerlik   Tamamlandı",
        "Doğum Yeri   Trabzon",
        "Uyruk   T.C.",
        "Sigara   Hayır",
    ];

    /// <summary>The values of the Turkish rows above: none may stay in the masked text.</summary>
    public static readonly string[] TurkishRowValues =
    [
        "Kadın", "Bekar", "01.02.1990", "34", NationalId, "B sınıfı", "A Rh+", "Belirtilmedi", "İyi", "Yok", "Tamamlandı", "Trabzon", "T.C.", "Hayır",
    ];

    /// <summary>The "Kişisel Bilgiler" table of a Turkish DOCX (label cell, value cell).</summary>
    public static readonly IReadOnlyList<IReadOnlyList<string>> TurkishPersonalTable =
    [
        ["Doğum Tarihi", "01.02.1990"],
        ["Doğum Yeri", "Trabzon"],
        ["Cinsiyet", "Erkek"],
        ["Medeni Hali", "Bekar"],
        ["Askerlik", "Tamamlandı (2016)"],
        ["TC Kimlik No", NationalId],
        ["Ehliyet", "B"],
        ["Referans", "Selin Aksoy"],
    ];

    /// <summary>A Turkish DOCX: the personal-details table under its heading, then the evidence.</summary>
    public static byte[] TurkishTableDocx() => SyntheticDocx.Build(new DocxContent
    {
        Paragraphs = ["IŞIK ÇAĞLAR ÖZTÜRK", "Yazılım Geliştirici", "Kişisel Bilgiler"],
        Table = TurkishPersonalTable,
        TrailingParagraphs = ["Deneyim", "Kuzey Rüzgârı Yazılım A.Ş. – Kıdemli Geliştirici (2018 – 2023)", "Mikroservis mimarisine geçişi yönettim; 14 servisi .NET 8'e taşıdım."],
    });

    /// <summary>A Turkish DOCX table without a heading above it: the rows alone must be caught.</summary>
    public static byte[] TurkishHeadlessTableDocx() => SyntheticDocx.Build(new DocxContent
    {
        Paragraphs = ["IŞIK ÇAĞLAR ÖZTÜRK", "Yazılım Geliştirici"],
        Table = TurkishPersonalTable,
        TrailingParagraphs = ["Deneyim", "Kuzey Rüzgârı Yazılım A.Ş. – Kıdemli Geliştirici (2018 – 2023)"],
    });

    // ---- English ----

    /// <summary>An English PDF: a middle initial, a name-bearing <c>.co.uk</c> domain, handles without <c>@</c>, labels without a separator, an NI number.</summary>
    public static readonly string[] EnglishPdfPage =
    [
        "Oliver J. Brennan-Hartley",
        "Data Engineer",
        "brennanhartley.co.uk · Skype: live:oliver.bh_1991",
        "Twitter/X: olly_b · GitHub: obh-dev · LinkedIn: oliver-bh",
        "Born in Sheffield, 1991 · Age 34",
        "Ref QQ 12 34 56 C",
        "Pronouns: he/him",
        "Home: (020) 7946 0000",
        "EXPERIENCE",
        "Northwind Analytics Ltd. – Data Engineer (2019 – 2024)",
        "Built a streaming pipeline in Kafka and Spark that cut report latency by 40%.",
        "Experience with GitHub Actions, Docker and Terraform.",
    ];

    /// <summary>An English DOCX: a maiden name, labels without a separator, family status.</summary>
    public static readonly string[] EnglishDocxParagraphs =
    [
        "Grace Holloway (née Carter)",
        "Product Analyst",
        "DOB 1988-05-21",
        "Pronouns: she/her",
        "Visa status: H-1B",
        "Mother of two; returned from parental leave in 2023.",
        "EXPERIENCE",
        "Brightfield Retail Group – Product Analyst (2016 – 2023)",
        "Designed the pricing dashboard used by 40 store managers.",
    ];

    /// <summary>English rows aligned with spaces only, and one table of label and value cells.</summary>
    public static readonly string[] EnglishSpacedRows =
    [
        "Date of birth   14/03/1991",
        "Age 34",
        "DOB 14.03.1991",
        "Born 1991",
        "Place of birth   Leeds",
        "Gender   Female",
        "Marital status   Married",
        "Nationality   Irish",
        "Visa status   Tier 2",
        "Military service   None",
        "Driving licence   Full",
        "Religion   None",
        "Health   Good",
        "Disability   None",
        "Blood type   O+",
        "Father's name   Peter",
        "Mother's name   Anne",
        "Smoking   No",
    ];

    public static readonly string[] EnglishRowValues =
    [
        "14/03/1991", "34", "14.03.1991", "1991", "Leeds", "Female", "Married", "Irish", "Tier 2", "None", "Full", "Good", "O+", "Peter", "Anne", "No",
    ];

    public static byte[] EnglishDocx() => SyntheticDocx.Build(new DocxContent
    {
        Paragraphs = EnglishDocxParagraphs,
        Table = [["Gender", "Female"], ["Nationality", "Irish"], ["Date of birth", "21 May 1988"], ["Languages", "English, Spanish"]],
    });

    public static byte[] TurkishPdf() => SyntheticPdf.Text(TurkishPdfPage, TurkishSidebarPage, TurkishSpacedRowsPage);

    public static byte[] EnglishPdf() => SyntheticPdf.Text(EnglishPdfPage, EnglishSpacedRows);
}
