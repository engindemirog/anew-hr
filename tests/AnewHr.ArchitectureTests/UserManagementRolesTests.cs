using System.Runtime.CompilerServices;
using AnewHr.Application.Common.Security;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0005, VERIFY round 1, I-1: every user-management request is for Administrators only. The
/// handlers' own checks (the actor re-check) also refuse other roles, so the declared roles are
/// pinned here on their own: each request declares exactly <see cref="Roles.Admin"/>.
/// </summary>
public sealed class UserManagementRolesTests
{
    private const string UsersFeature = "AnewHr.Application.Features.Users";

    private static IReadOnlyList<Type> UserManagementRequests() =>
        ApplicationAssembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.Namespace?.StartsWith(UsersFeature, StringComparison.Ordinal) == true)
            .Where(t => typeof(IBaseRequest).IsAssignableFrom(t))
            .ToList();

    [Fact]
    public void Every_user_management_request_declares_exactly_the_administrator_role()
    {
        var declared = UserManagementRequests().ToDictionary(
            t => t.Name,
            t => RuntimeHelpers.GetUninitializedObject(t) is ISecuredRequest secured ? secured.Roles : null);

        declared.Where(d => d.Value is null).Select(d => d.Key).ShouldBeEmpty("a user-management request is never anonymous");
        declared.Where(d => d.Value is not [Roles.Admin]).Select(d => d.Key).ShouldBeEmpty("each declares exactly Roles.Admin");
    }

    [Fact]
    public void The_scan_sees_every_user_management_request()
    {
        // Guards against a scan that silently finds fewer requests (a moved namespace, the wrong assembly).
        UserManagementRequests().Select(t => t.Name).ShouldBe(
            ["AddUserCommand", "ChangeRoleCommand", "DeactivateUserCommand", "IssueSetupLinkCommand", "ReactivateUserCommand", "ResetSecondFactorCommand", "GetUserQuery", "ListUsersQuery"],
            ignoreOrder: true);
    }
}
