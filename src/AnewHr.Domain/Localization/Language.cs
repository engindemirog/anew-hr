using AnewHr.Domain.Common;

namespace AnewHr.Domain.Localization;

/// <summary>
/// A language an organization offers (spec 0006, BR-12a). English and Turkish are built in: their texts
/// ship with the product. An added language carries the organization's translations. Removing one keeps
/// the row and its translations (BR-12e); adding the tag again restores both.
/// </summary>
public sealed class Language : ITenantOwned
{
    public const int NameMaxLength = 50;

    private Language()
    {
        Tag = Name = string.Empty;
    }

    private Language(Guid id, Guid tenantId, string tag, string name, bool isBuiltIn, bool isDefault, DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        Tag = tag;
        Name = name.Trim();
        IsBuiltIn = isBuiltIn;
        IsDefault = isDefault;
        CreatedAt = UpdatedAt = now;
    }

    /// <summary>What a new organization offers: English, its default, and Turkish (spec 0006, AC-1).</summary>
    public static IReadOnlyList<Language> BuiltIns(Guid tenantId, DateTimeOffset now) =>
    [
        new(Guid.CreateVersion7(now), tenantId, LanguageTag.English, "English", isBuiltIn: true, isDefault: true, now),
        new(Guid.CreateVersion7(now), tenantId, LanguageTag.Turkish, "Türkçe", isBuiltIn: true, isDefault: false, now),
    ];

    /// <summary>A language the Administrator adds; <paramref name="tag"/> is already normalized.</summary>
    public static Language Add(Guid id, Guid tenantId, string tag, string name, DateTimeOffset now) =>
        new(id, tenantId, tag, name, isBuiltIn: false, isDefault: false, now);

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    /// <summary>The normalized tag (<see cref="LanguageTag.TryNormalize"/>), unique in the organization in any case.</summary>
    public string Tag { get; private set; }

    /// <summary>The language's own name, as the switches show it ("Deutsch").</summary>
    public string Name { get; private set; }

    public bool IsBuiltIn { get; private set; }

    public bool IsDefault { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The last change to the language or its translations: the texts' version (ETag).</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? RemovedAt { get; private set; }

    public bool IsActive => RemovedAt is null;

    /// <summary>English is the last fallback and the default is what everyone else sees: neither goes (BR-12c, AC-6).</summary>
    public bool CanBeRemoved => IsActive && !IsDefault && Tag != LanguageTag.English;

    public string Version => $"{Tag}-{UpdatedAt.UtcTicks:x}";

    public void Remove(DateTimeOffset now)
    {
        if (!CanBeRemoved)
        {
            throw new InvalidOperationException("English, the default and a removed language cannot be removed.");
        }

        RemovedAt = now;
        UpdatedAt = now;
    }

    /// <summary>The tag is added again: the row and every translation saved before come back (AC-8).</summary>
    public void Restore(string name, DateTimeOffset now)
    {
        if (IsActive)
        {
            throw new InvalidOperationException("Only a removed language is restored.");
        }

        Name = name.Trim();
        RemovedAt = null;
        UpdatedAt = now;
    }

    public void MakeDefault()
    {
        if (!IsActive)
        {
            throw new InvalidOperationException("A removed language cannot be the default.");
        }

        IsDefault = true;
    }

    public void ClearDefault() => IsDefault = false;

    /// <summary>A translation of this language changed: its texts have a new version.</summary>
    public void Touch(DateTimeOffset now) => UpdatedAt = now;
}
