using AnewHr.Domain.Identity;

namespace AnewHr.Application.Common.Persistence;

/// <summary>Setup links of the current tenant (tenant filter, A7), as the Administrator issues and cancels them.</summary>
public interface ISetupLinkRepository
{
    void Add(SetupLink link);

    /// <summary>Marks the user's unused links replaced, so only a newer one (if any) works (spec 0005, Requirement 3, 6).</summary>
    Task ReplaceUnusedAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);
}
