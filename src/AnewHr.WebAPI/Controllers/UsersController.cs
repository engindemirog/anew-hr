using AnewHr.Application.Features.Users;
using AnewHr.Application.Features.Users.Commands.AddUser;
using AnewHr.Application.Features.Users.Commands.ChangeRole;
using AnewHr.Application.Features.Users.Commands.DeactivateUser;
using AnewHr.Application.Features.Users.Commands.IssueSetupLink;
using AnewHr.Application.Features.Users.Commands.ReactivateUser;
using AnewHr.Application.Features.Users.Commands.ResetSecondFactor;
using AnewHr.Application.Features.Users.Queries.GetUser;
using AnewHr.Application.Features.Users.Queries.ListUsers;
using AnewHr.Domain.Identity;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>User management for Administrators (spec 0002, list; spec 0005, the lifecycle; spec 0007, second-factor reset).</summary>
[ApiController]
[Route("api/v1/users")]
public sealed class UsersController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ListUsersResponse>> List(CancellationToken cancellationToken) =>
        Ok(await sender.Send(new ListUsersQuery(), cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<UserDetails>> Get(Guid id, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new GetUserQuery(id), cancellationToken));

    /// <summary>Adds an invited user; the answer carries the setup link's secret this once (spec 0005, AC-1).</summary>
    [HttpPost]
    public async Task<ActionResult<IssuedSetupLink>> Add(AddUserRequest request, CancellationToken cancellationToken) =>
        NotStored(await sender.Send(new AddUserCommand(request.FullName ?? string.Empty, request.Email ?? string.Empty, request.Role ?? NoRole), cancellationToken));

    [HttpPost("{id:guid}/setup-link")]
    public async Task<ActionResult<IssuedSetupLink>> IssueSetupLink(Guid id, CancellationToken cancellationToken) =>
        NotStored(await sender.Send(new IssueSetupLinkCommand(id), cancellationToken));

    [HttpPut("{id:guid}/role")]
    public async Task<IActionResult> ChangeRole(Guid id, ChangeRoleRequest request, CancellationToken cancellationToken)
    {
        await sender.Send(new ChangeRoleCommand(id, request.Role ?? NoRole), cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/deactivate")]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken cancellationToken)
    {
        await sender.Send(new DeactivateUserCommand(id), cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/reactivate")]
    public async Task<ActionResult<ReactivateUserResponse>> Reactivate(Guid id, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new ReactivateUserCommand(id), cancellationToken));

    /// <summary>Resets another user's second factor (spec 0007); no body, so nothing secret travels.</summary>
    [HttpPost("{id:guid}/second-factor/reset")]
    public async Task<IActionResult> ResetSecondFactor(Guid id, CancellationToken cancellationToken)
    {
        await sender.Send(new ResetSecondFactorCommand(id), cancellationToken);
        return NoContent();
    }

    /// <summary>No cache keeps the setup link (spec 0005, AC-11).</summary>
    private OkObjectResult NotStored(IssuedSetupLink issued)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(issued);
    }

    /// <summary>No role given: the validator answers "required" (after access is decided, default deny).</summary>
    private const Role NoRole = (Role)(-1);

    // Every member optional: access is decided in the Application pipeline before any validation (spec 0002, AC-9).
    public sealed record AddUserRequest(string? FullName, string? Email, Role? Role);

    public sealed record ChangeRoleRequest(Role? Role);
}
