namespace AnewHr.Application.Common.Persistence;

/// <summary>A member of staff as another module may see them: id and name, no e-mail (spec 0008, Clarify).</summary>
public sealed record StaffMember(Guid Id, string FullName);

/// <summary>
/// Identity's published read port (architecture A5): what other modules may know about the
/// organization's staff, without reaching Identity's repositories or entities. Current tenant only (A7).
/// </summary>
public interface IStaffDirectory
{
    /// <summary>An active user of the organization whose role is Hiring Manager.</summary>
    Task<bool> IsActiveHiringManagerAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The organization's active Hiring Managers, by name.</summary>
    Task<IReadOnlyList<StaffMember>> ListActiveHiringManagersAsync(CancellationToken cancellationToken);

    /// <summary>The names of the given users of the organization, whatever their role or status now.</summary>
    Task<IReadOnlyDictionary<Guid, string>> FullNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
