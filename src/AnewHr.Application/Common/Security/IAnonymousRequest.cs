namespace AnewHr.Application.Common.Security;

/// <summary>
/// Marks a request as deliberately reachable without authentication — the only exception to
/// default deny (docs/security.md, AuthN / AuthZ). Every other request implements ISecuredRequest.
/// </summary>
public interface IAnonymousRequest;
