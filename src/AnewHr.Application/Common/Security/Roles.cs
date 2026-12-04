using AnewHr.Domain.Identity;

namespace AnewHr.Application.Common.Security;

/// <summary>Role names as they appear in <c>ISecuredRequest.Roles</c> and in the access token.</summary>
public static class Roles
{
    public const string Admin = nameof(Role.Admin);
    public const string HrManager = nameof(Role.HrManager);
    public const string HrSpecialist = nameof(Role.HrSpecialist);
    public const string HiringManager = nameof(Role.HiringManager);
    public const string Employee = nameof(Role.Employee);

    /// <summary>Every staff role: for operations any signed-in person may run.</summary>
    public static readonly string[] AnySignedIn = [Admin, HrManager, HrSpecialist, HiringManager, Employee];
}
