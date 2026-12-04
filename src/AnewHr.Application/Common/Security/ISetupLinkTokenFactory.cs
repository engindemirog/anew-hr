namespace AnewHr.Application.Common.Security;

/// <summary>A setup link's secret part and the hash that is stored (spec 0005). The token never prints.</summary>
public sealed record SetupLinkToken(string Token, string Hash)
{
    public override string ToString() => $"{nameof(SetupLinkToken)} {{ Hash = {Hash} }}";
}

/// <summary>
/// Creates unguessable setup-link tokens. A fast unsalted hash is enough here because the token has
/// 256 random bits; short codes need a keyed hash instead (docs/conventions.md, Known traps; spec 0004 M-1).
/// </summary>
public interface ISetupLinkTokenFactory
{
    SetupLinkToken Create();

    string HashOf(string token);
}
