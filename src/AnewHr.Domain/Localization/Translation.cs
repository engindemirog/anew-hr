using AnewHr.Domain.Common;

namespace AnewHr.Domain.Localization;

/// <summary>
/// An organization's text for one product key in one added language (spec 0006, Requirement 3). Shown
/// as plain text only. Kept when its language is removed, and used again when the tag returns (BR-12e).
/// </summary>
public sealed class Translation : ITenantOwned
{
    public const int TextMaxLength = 1000;
    public const int KeyMaxLength = 200;

    private Translation()
    {
        LanguageTag = Key = Text = string.Empty;
    }

    public Translation(Guid id, Guid tenantId, string languageTag, string key, string text, DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        LanguageTag = languageTag;
        Key = key;
        Text = text;
        UpdatedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string LanguageTag { get; private set; }

    public string Key { get; private set; }

    public string Text { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public void Change(string text, DateTimeOffset now)
    {
        Text = text;
        UpdatedAt = now;
    }
}
