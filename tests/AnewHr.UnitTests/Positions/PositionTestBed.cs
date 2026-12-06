using AnewHr.Application.Features.Positions;
using AnewHr.Application.Features.Positions.Commands.CreatePosition;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Time.Testing;

namespace AnewHr.UnitTests.Positions;

/// <summary>An organization with its staff and a signed-in HR Specialist, for the spec 0008 handlers.</summary>
public sealed class PositionTestBed
{
    public static readonly DateTimeOffset Start = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    public PositionTestBed(InMemoryPositionStore? store = null)
    {
        Store = store ?? new InMemoryPositionStore();
        Hilal = AddStaff("Hilal Hiring", Role.HiringManager);
        Specialist = AddStaff("Sena Specialist", Role.HrSpecialist);
        Actor = As(Specialist);
    }

    public Guid TenantId { get; } = Guid.NewGuid();

    public InMemoryPositionStore Store { get; }

    public FakeTimeProvider Time { get; } = new(Start);

    /// <summary>An active Hiring Manager of the organization.</summary>
    public User Hilal { get; }

    public User Specialist { get; }

    public FakeCurrentUser Actor { get; set; }

    public PositionManagement Management => new(Actor, Visibility, Store, Store, Store, Store);

    public PositionVisibility Visibility => new(Actor);

    /// <summary>What the spec 0009 criteria commands share.</summary>
    public AnewHr.Application.Features.Criteria.CriteriaManagement Criteria => new(Management, Store, Store, Time);

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public FakeCurrentUser As(User user) => new() { UserId = user.Id, TenantId = user.TenantId, SessionId = Guid.NewGuid(), Role = user.Role };

    public User AddStaff(string name, Role role, UserStatus status = UserStatus.Active)
    {
        string email = $"{name.Replace(' ', '.').ToLowerInvariant()}@acme.test";
        User user = status == UserStatus.Invited
            ? User.Invite(Guid.NewGuid(), TenantId, name, email, role, Start)
            : new User(Guid.NewGuid(), TenantId, name, email, "hash", role, Start);
        if (status == UserStatus.Deactivated)
        {
            user.Deactivate();
        }

        Store.Staff.Add(user);
        return user;
    }

    public CreatePositionCommandHandler CreateHandler() => new(Management, Store, Store, Store, Time);

    public Task<CreatedPosition> CreateAsync(string title = "Backend Developer", string unit = "Engineering", Guid? hiringManager = null, string postingText = "We are hiring.") =>
        CreateHandler().Handle(new CreatePositionCommand(title, unit, hiringManager, postingText), Ct);

    /// <summary>A saved position in the given status, created a minute after the previous one.</summary>
    public Position Seed(PositionStatus status = PositionStatus.Draft, Guid? hiringManager = null, string postingText = "We are hiring.", string title = "Backend Developer")
    {
        int number = Store.Positions.Count + 1;
        Position position = Position.Create(Guid.NewGuid(), TenantId, 2026, number, title, "Engineering", hiringManager, postingText, Specialist.Id, Start.AddMinutes(number));
        if (status == PositionStatus.Open)
        {
            position.Open(Start);
        }
        else if (status == PositionStatus.Closed)
        {
            position.Close(Start);
        }

        return Store.Seed(position);
    }

    /// <summary>Spec 0014's converter, with the engine the test gives it.</summary>
    public AnewHr.Application.Features.Criteria.Suggestions.CriteriaSuggestionManagement Suggestions(AnewHr.Application.Common.Engine.IEngineGateway engine) =>
        new(Management, Criteria, Store, Store, engine, Store, Time);

    /// <summary>The version a screen that loaded the position now would send back.</summary>
    public uint VersionOf(Position position) => Store.VersionOf(position);
}
