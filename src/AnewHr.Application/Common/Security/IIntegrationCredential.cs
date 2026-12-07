namespace AnewHr.Application.Common.Security;

/// <summary>
/// The integration key the current request presents (spec 0023): read from the request's authorization header on the
/// integration API's addresses only, never from the address (query string). <see langword="null"/> when none was sent
/// or what was sent is not shaped like a key — the behaviour answers both like any other failure (AC-5).
/// </summary>
public interface IIntegrationCredential
{
    IntegrationKeyText? Presented { get; }
}
