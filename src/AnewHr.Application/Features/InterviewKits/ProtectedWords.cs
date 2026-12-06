using AnewHr.Application.Features.MatchAssessments;

namespace AnewHr.Application.Features.InterviewKits;

/// <summary>
/// The product's own check that an engine-suggested question does not touch a protected characteristic (spec 0018,
/// Clarify, Protected characteristics; S7, no discrimination): a fixed list per language (English and Turkish) of words and
/// phrases for age and birth, gender, marital or family status, pregnancy and children, religion or belief, ethnic origin
/// and race, nationality or citizenship, health or disability, political opinion, union membership, sexual orientation,
/// military service and appearance. A text touches one when a listed entry stands in it as whole consecutive words.
/// <para>
/// Compared in the one fold of engine text against product text (plan amendment A-5): <see cref="ExplanationQuoteCheck.Words"/>
/// — compatibility forms unfolded, lower case, the Turkish <c>İ</c>, <c>I</c>, <c>ı</c>, <c>i</c> as one letter, diacritics
/// dropped, every run of letters, digits and marks a word — so <c>YAŞ</c>, <c>yaş</c> and a full-width <c>ａｇｅ</c> are all
/// found, and <c>manage</c> is not <c>age</c>. An entry that also stands in the criterion's own text does not count for
/// that criterion (a criterion "Health-sector software" may get <i>health</i> back); its note exempts nothing — a note
/// warning "never ask whether the candidate is married" must not let that question through (spec Revision 1, review
/// round 1 L-2). Words ordinary in job talk are
/// listed only as phrases (<c>health condition</c>, not <c>health</c>; <c>racial</c>, not <c>race</c>; no <c>child</c>).
/// Turkish is agglutinative and the match is whole-word: the common inflected forms are listed one by one; other
/// inflections and paraphrases rely on the instructions and the person who accepts (B-119, B-139). The caller has refused
/// any text holding an invisible character first, so none can split a listed word. Pure: no I/O.
/// </para>
/// </summary>
public sealed class ProtectedWords
{
    /// <summary>English entries (words and phrases), as written; folded once at start-up.</summary>
    public static readonly IReadOnlyList<string> English =
    [
        "age", "ages", "aged", "how old", "date of birth", "birth date", "birthday", "born", "year of birth",
        "gender", "sex", "sexual orientation", "sexuality", "gay", "lesbian", "transgender",
        "married", "marriage", "marital", "spouse", "husband", "wife", "divorced", "widowed", "girlfriend", "boyfriend",
        "your family", "start a family", "have a family", "family status", "your parents", "engaged to",
        "pregnant", "pregnancy", "maternity", "paternity", "children", "kids", "have kids", "family planning", "childcare",
        "religion", "religious", "beliefs", "church", "mosque", "synagogue", "pray", "prayer",
        "ethnic", "ethnicity", "racial", "skin colour", "skin color",
        "nationality", "citizenship", "citizen", "immigrant", "immigration status", "native country", "where are you from",
        "health condition", "health conditions", "health problem", "health problems", "health issue", "health issues", "your health",
        "medical condition", "medical conditions", "illness", "illnesses", "disability", "disabilities", "disabled", "chronic",
        "political opinion", "political opinions", "political views", "political party", "political affiliation", "union membership", "trade union", "labor union", "labour union",
        "military service", "conscription",
        "appearance", "your weight", "your height", "how tall",
    ];

    /// <summary>Turkish entries (words, common inflected forms and phrases), as written; folded once at start-up.</summary>
    public static readonly IReadOnlyList<string> Turkish =
    [
        "yaş", "yaşı", "yaşınız", "yaşınızı", "yaşında", "yaşındasınız", "kaç yaşında", "doğum tarihi", "doğum tarihiniz", "doğum yılı", "doğum yılınız", "doğumlu",
        "cinsiyet", "cinsiyetiniz", "cinsel yönelim", "cinsel yöneliminiz",
        "evli", "evlilik", "evli misiniz", "bekar", "bekâr", "medeni hal", "medeni haliniz", "medeni durum", "medeni durumunuz", "eşiniz", "eşinizin", "boşanmış",
        "evlenmek", "evlenmeyi", "evlenme", "evlenmeniz", "evlenmenizi", "evlenecek", "evleneceksiniz", "evleneceğiniz", "evlendiniz", "evlendiğiniz",
        "nişanlı", "nişanlınız", "nişanlınızın",
        "aile", "aileniz", "ailenizin", "ailenizi", "ailenize", "ailenizde", "ailenizden", "ailenizle",
        "hamile", "hamilelik", "gebelik", "gebe", "çocuğunuz", "çocuklarınız", "çocuk sahibi", "çocuk planı", "çocuk planınız",
        "din", "dininiz", "dini", "dinî", "inancınız", "inancınızı", "inancınıza", "inançlarınız", "inançlarınızı", "inançlarınıza", "inançlarınızın", "dini inanç", "mezhep", "mezhebiniz", "ibadet", "namaz", "oruç",
        "etnik", "etnik köken", "etnik kökeniniz", "ırk", "ırkınız", "ten rengi",
        "milliyet", "milliyetiniz", "uyruk", "uyruğunuz", "vatandaşlık", "vatandaşlığınız", "nerelisiniz", "memleketiniz",
        "sağlık durumu", "sağlık durumunuz", "sağlık sorunu", "sağlık sorununuz", "sağlık sorunlarınız", "sağlığınız",
        "hastalık", "hastalığınız", "hastalıklarınız", "kronik", "engelli", "engellilik", "engelliliğiniz", "engel durumunuz",
        "siyasi görüş", "siyasi görüşünüz", "siyasi parti", "parti üyeliği", "partiniz", "sendika", "sendikaya", "sendikal", "sendika üyeliği",
        "askerlik", "askerlik durumu", "askerlik durumunuz", "askerliğinizi",
        "dış görünüş", "görünüşünüz", "kilonuz", "boyunuz",
    ];

    /// <summary>The product's list: English and Turkish together, folded.</summary>
    public static readonly ProtectedWords Product = new([.. English, .. Turkish]);

    private readonly IReadOnlyList<string[]> _entries;

    /// <summary>A list of entries (words or phrases), folded once. An entry that folds to no word is refused.</summary>
    public ProtectedWords(IEnumerable<string> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        List<string[]> folded = [];
        foreach (string entry in entries)
        {
            string[] words = [.. ExplanationQuoteCheck.Words(entry)];
            if (words.Length == 0)
            {
                throw new ArgumentException("An entry holds at least one word.", nameof(entries));
            }

            folded.Add(words);
        }

        _entries = folded;
    }

    /// <summary>How many entries the list holds.</summary>
    public int Count => _entries.Count;

    /// <summary>
    /// Whether <paramref name="text"/> holds a listed entry as whole consecutive words that does not also stand in
    /// <paramref name="criterionText"/> (the criterion's own text only, never its note).
    /// </summary>
    public bool Touches(string text, string criterionText)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(criterionText);
        IReadOnlyList<string> words = ExplanationQuoteCheck.Words(text);
        if (words.Count == 0)
        {
            return false;
        }

        IReadOnlyList<string>? criterionWords = null;
        foreach (string[] entry in _entries)
        {
            if (Holds(words, entry))
            {
                criterionWords ??= ExplanationQuoteCheck.Words(criterionText);
                if (!Holds(criterionWords, entry))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool Holds(IReadOnlyList<string> words, string[] entry)
    {
        for (int i = 0; i + entry.Length <= words.Count; i++)
        {
            int j = 0;
            while (j < entry.Length && string.Equals(words[i + j], entry[j], StringComparison.Ordinal))
            {
                j++;
            }

            if (j == entry.Length)
            {
                return true;
            }
        }

        return false;
    }

    public override string ToString() => $"{nameof(ProtectedWords)} {{ Entries = {_entries.Count} }}";
}
