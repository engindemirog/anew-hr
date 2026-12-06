namespace AnewHr.Domain.Identity;

/// <summary>
/// What an integration key may read (spec 0023, Clarify, Permissions): a fixed product list, read only. No write
/// permission and no "full access" exists; a key holds one or both.
/// </summary>
public enum IntegrationPermission
{
    /// <summary>The organization's <i>Open</i> and <i>Closed</i> positions.</summary>
    ReadPositions,

    /// <summary>The masked applications of one such position.</summary>
    ReadApplications,
}
