using AnewHr.Application.Common.Engine;

namespace AnewHr.Application.Common.Security;

/// <summary>
/// Encrypts an organization's provider key for storage with a key kept outside the database (spec 0013, Clarify, The
/// key; S7; ADR-0004): a database dump alone reveals no key, and the stored value is bound to its organization.
/// </summary>
public interface IProviderKeyProtector
{
    string Protect(ProviderApiKey key, Guid tenantId);

    /// <summary>The key; none when the stored value was altered or belongs to another organization (then the key counts as rejected).</summary>
    ProviderApiKey? Unprotect(string protectedKey, Guid tenantId);
}
