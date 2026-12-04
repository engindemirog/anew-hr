using AnewHr.Domain.Identity;

namespace AnewHr.Application.Common.Security;

/// <summary>The signed-in person of the current request, if any; read from the access token.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    Guid? UserId { get; }

    Guid? TenantId { get; }

    Guid? SessionId { get; }

    Role? Role { get; }
}
