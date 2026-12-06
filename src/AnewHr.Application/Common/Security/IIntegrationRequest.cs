using AnewHr.Domain.Identity;

namespace AnewHr.Application.Common.Security;

/// <summary>
/// The third request kind (spec 0023), beside <c>ISecuredRequest</c> and <see cref="IAnonymousRequest"/>: a read of the
/// integration API, reachable only with a verified integration key that holds <see cref="Permission"/>. It is never a
/// staff request: no person's sign-in reaches it and a key reaches nothing else (AC-6). The organization is the key's
/// (<see cref="IIntegrationCaller"/>), never anything the caller sends (AC-5).
/// </summary>
public interface IIntegrationRequest
{
    IntegrationPermission Permission { get; }
}
