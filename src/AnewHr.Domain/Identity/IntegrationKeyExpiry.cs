namespace AnewHr.Domain.Identity;

/// <summary>A key's expiry, in days from its creation: one of a fixed list (spec 0023, Clarify, Expiry; AC-1).</summary>
public static class IntegrationKeyExpiry
{
    public static readonly IReadOnlyList<int> AllowedDays = [30, 90, 180, 365];

    public const int DefaultDays = 90;

    public static bool IsAllowed(int days) => AllowedDays.Contains(days);
}
