namespace AnewHr.Application.Features.Users;

/// <summary>
/// The setup link's secret, returned once to the Administrator who issued it and never again
/// (spec 0005, AC-1, AC-11). The web app places it in the link's fragment, so it reaches no server log.
/// </summary>
public sealed record IssuedSetupLink(Guid UserId, string Token, DateTimeOffset ValidUntil)
{
    public override string ToString() => $"{nameof(IssuedSetupLink)} {{ UserId = {UserId}, ValidUntil = {ValidUntil:O} }}";
}
