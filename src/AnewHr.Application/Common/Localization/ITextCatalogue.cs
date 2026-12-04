namespace AnewHr.Application.Common.Localization;

/// <summary>
/// Every product text by key, in English: what a language added by an organization translates
/// (spec 0006, Requirement 3). Built from the web app's own English file, in its order.
/// </summary>
public interface ITextCatalogue
{
    IReadOnlyDictionary<string, string> English { get; }
}
