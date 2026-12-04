namespace AnewHr.Application.Common.Security;

public sealed record SessionToken(string Token, string Hash);

/// <summary>Creates unguessable session tokens; only their hash is stored.</summary>
public interface ISessionTokenFactory
{
    SessionToken Create();

    string HashOf(string token);
}
