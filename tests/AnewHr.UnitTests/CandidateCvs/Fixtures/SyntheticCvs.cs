namespace AnewHr.UnitTests.CandidateCvs.Fixtures;

/// <summary>A synthetic person as HR recorded them: no real person, employer, school or contact.</summary>
public sealed record SyntheticPerson(string FullName, string Email, string Phone);

/// <summary>
/// Synthetic CVs in Turkish and English (spec 0015, AC-4): every kind of identifying detail the masking replaces, in the
/// tricky forms (upper case with <c>İ</c>, a name split across a line break, a link without a scheme, Turkish and
/// international phone spellings), next to the evidence that must stay verbatim. Every name, employer, school, address,
/// e-mail and number here is invented; e-mail domains are <c>.test</c>.
/// </summary>
public static class SyntheticCvs
{
    public static readonly SyntheticPerson Ayse = new("Ayşe Nur Yılmaz", "ayse.yilmaz@example.test", "+90 500 000 12 34");

    public static readonly SyntheticPerson Oliver = new("Oliver Brennan-Hartley", "oliver.bh@example.test", "+44 20 7946 0000");

    public static readonly SyntheticPerson Isik = new("Işık Çağlar Öztürk", "isik.ozturk@example.test", "0 (500) 000 98 76");

    /// <summary>A Turkish CV, page 1: contact block, personal details, experience.</summary>
    public static readonly string[] TurkishPage1 =
    [
        "AYŞE NUR YILMAZ",
        "Kıdemli Muhasebe Uzmanı",
        "E-posta: ayse.yilmaz@example.test | Tel: +90 (500) 000 12 34",
        "linkedin.com/in/aysenuryilmaz · github.com/ayilmaz · @aysenur_y",
        "Adres: Moda Mahallesi, Bahariye Caddesi No: 12 Daire 4, 34710 Kadıköy/İstanbul",
        "Doğum Tarihi: 01.02.1990",
        "Cinsiyet: Kadın",
        "Medeni Hal: Evli",
        "Askerlik Durumu: Muaf",
        "Uyruk: T.C.",
        "DENEYİM",
        "Mavi Liman Lojistik A.Ş. – Kıdemli Muhasebe Uzmanı (03.2019 – Günümüz)",
        "Aylık kapanış süresini 5 günden 3 güne indirdim.",
    ];

    /// <summary>A Turkish CV, page 2: more evidence, a reference to the person in lower case and another phone spelling.</summary>
    public static readonly string[] TurkishPage2 =
    [
        "EĞİTİM",
        "Karadeniz Teknik Akademisi, İşletme Lisans (2008 – 2012)",
        "YETENEKLER",
        "SAP FI, Excel, IFRS, Vergi mevzuatı",
        "Referans: ayşe yılmaz için 0500.000.12.34 veya 0 (500) 000 12 34",
        "Kişisel site: www.ayseyilmaz.example.test",
    ];

    /// <summary>The evidence of the Turkish CV that must stay exactly as written.</summary>
    public static readonly string[] TurkishEvidence =
    [
        "Kıdemli Muhasebe Uzmanı",
        "Mavi Liman Lojistik A.Ş. – Kıdemli Muhasebe Uzmanı (03.2019 – Günümüz)",
        "Aylık kapanış süresini 5 günden 3 güne indirdim.",
        "Karadeniz Teknik Akademisi, İşletme Lisans (2008 – 2012)",
        "SAP FI, Excel, IFRS, Vergi mevzuatı",
    ];

    /// <summary>An English CV, one page.</summary>
    public static readonly string[] EnglishPage =
    [
        "Oliver Brennan-Hartley",
        "Data Engineer",
        "oliver.bh@example.test · +44 20 7946 0000 · https://oliverbh.example.dev/portfolio",
        "Address: 221 Fictional Street, Flat 3, London SW1A 9ZZ",
        "Date of birth: 14 March 1991",
        "Gender: Male",
        "Marital status: Single",
        "Nationality: British",
        "Military service: Not applicable",
        "Photo: attached",
        "EXPERIENCE",
        "Northwind Analytics Ltd. – Data Engineer (2019 – 2024)",
        "Built a streaming pipeline in Kafka and Spark that cut report latency by 40%.",
        "EDUCATION",
        "Westbrook Institute of Technology, BSc Computer Science (2010 – 2013)",
        "SKILLS",
        "Python, SQL, ASP.NET, Airflow",
        "Contact OLIVER on twitter @oliver_codes or call (212) 555-0147.",
        "Brennan-",
        "Hartley, references on request.",
    ];

    public static readonly string[] EnglishEvidence =
    [
        "Data Engineer",
        "Northwind Analytics Ltd. – Data Engineer (2019 – 2024)",
        "Built a streaming pipeline in Kafka and Spark that cut report latency by 40%.",
        "Westbrook Institute of Technology, BSc Computer Science (2010 – 2013)",
        "Python, SQL, ASP.NET, Airflow",
    ];

    /// <summary>A Turkish DOCX body: the dotless and dotted i in the name, a table and a text box.</summary>
    public static readonly string[] TurkishDocxParagraphs =
    [
        "IŞIK ÇAĞLAR ÖZTÜRK",
        "Yazılım Geliştirici",
        "isik.ozturk@example.test – 0 (500) 000 98 76 – gitlab.com/isikozturk",
        "Yaş: 31",
        "Ehliyet: B",
        "Bağlarbaşı Mah. Gül Sk. No:7 D:3 Üsküdar",
        "Deneyim: Kuzey Rüzgârı Yazılım A.Ş. – Kıdemli Geliştirici (2018 – 2023)",
        "Mikroservis mimarisine geçişi yönettim; 14 servisi .NET 8'e taşıdım.",
        "Işık bu projede ekibin lideriydi.",
    ];

    public static readonly string[] TurkishDocxEvidence =
    [
        "Yazılım Geliştirici",
        "Deneyim: Kuzey Rüzgârı Yazılım A.Ş. – Kıdemli Geliştirici (2018 – 2023)",
        "Mikroservis mimarisine geçişi yönettim; 14 servisi .NET 8'e taşıdım.",
    ];

    /// <summary>The header and footer of the DOCX carry the contact lines Word users often put there.</summary>
    public const string DocxHeader = "Işık Öztürk – CV – isik.ozturk@example.test";

    public const string DocxFooter = "Sayfa 1 – Gizli – 0 (500) 000 98 76";

    /// <summary>A phrase seeded in a CV to prove it never reaches a masked answer or a log line (AC-7, AC-9).</summary>
    public const string DistinctivePhrase = "Zephyrine quartz ledger reconciliation";

    public static byte[] TurkishPdf() => SyntheticPdf.Text(TurkishPage1, TurkishPage2);

    public static byte[] EnglishPdf() => SyntheticPdf.Text(EnglishPage);

    public static byte[] TurkishDocx() => SyntheticDocx.Build(new DocxContent
    {
        Paragraphs = TurkishDocxParagraphs,
        Table = [["Diller", "İngilizce (C1), Almanca (B1)"]],
        TextBox = "Sertifika: Azure Developer Associate (2022)",
        Header = DocxHeader,
        Footer = DocxFooter,
    });

    /// <summary>An English DOCX holding the distinctive phrase, for the masking and log checks.</summary>
    public static byte[] EnglishDocxWithPhrase() => SyntheticDocx.Paragraphs(
        "Oliver Brennan-Hartley",
        "oliver.bh@example.test",
        $"Led the {DistinctivePhrase} project at Northwind Analytics Ltd. from 2019 to 2024.",
        "Python, SQL and Airflow every day; mentoring two junior engineers.");
}
