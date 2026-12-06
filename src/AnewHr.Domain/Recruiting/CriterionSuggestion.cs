using AnewHr.Domain.Common;

namespace AnewHr.Domain.Recruiting;

/// <summary>
/// One criterion the engine suggested from a position's posting text (spec 0014): a text, a type, a note on how it can
/// be checked and the passage of the posting it rests on, in the engine's order (<see cref="Place"/>, from 1). It is the
/// engine's proposal, kept exactly as the engine wrote it and never changed (BR-10): what a human made of it is a
/// <see cref="SuggestionDecision"/> apart from it, and an accepted criterion is a <see cref="Criterion"/> of its own.
/// Text, note and passage are the engine's reading of HR's own content: shown as text, never logged.
/// </summary>
public sealed class CriterionSuggestion : ITenantOwned
{
    private CriterionSuggestion()
    {
        Text = VerifiabilityNote = PostingPassage = string.Empty;
    }

    internal CriterionSuggestion(Guid id, Guid tenantId, Guid runId, int place, SuggestedCriterion suggested)
        : this()
    {
        Id = id;
        TenantId = tenantId;
        RunId = runId;
        Place = place;
        Text = suggested.Text;
        Type = suggested.Type;
        VerifiabilityNote = suggested.VerifiabilityNote;
        PostingPassage = suggested.PostingPassage;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid RunId { get; private set; }

    /// <summary>The place in the engine's order among the suggestions kept, from 1 to 30.</summary>
    public int Place { get; private set; }

    public string Text { get; private set; }

    public CriterionType Type { get; private set; }

    public string VerifiabilityNote { get; private set; }

    public string PostingPassage { get; private set; }

    /// <summary>
    /// Whether <paramref name="text"/>, <paramref name="type"/> or <paramref name="note"/>, as a human saved them, differ
    /// from the suggestion after trimming (spec 0014, Clarify, Deciding): an unchanged edit counts as accepted.
    /// </summary>
    public bool DiffersFrom(string text, CriterionType type, string note) =>
        !string.Equals(text.Trim(), Text.Trim(), StringComparison.Ordinal)
        || type != Type
        || !string.Equals(note.Trim(), VerifiabilityNote.Trim(), StringComparison.Ordinal);

    /// <summary>Text, note and passage are content: the text form names the suggestion by id and place only.</summary>
    public override string ToString() => $"{nameof(CriterionSuggestion)} {{ Id = {Id}, Place = {Place}, Type = {Type} }}";
}

/// <summary>One suggestion of an engine answer, as read, before the set-aside rules (spec 0014).</summary>
public sealed record SuggestedCriterion(string Text, CriterionType Type, string VerifiabilityNote, string PostingPassage)
{
    /// <summary>Engine content: never printed (docs/security.md, Logs).</summary>
    public override string ToString() => $"{nameof(SuggestedCriterion)} {{ Type = {Type} }}";
}
