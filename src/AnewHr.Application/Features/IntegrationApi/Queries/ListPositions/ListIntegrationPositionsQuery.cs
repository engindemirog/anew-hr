using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using FluentValidation;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.IntegrationApi.Queries.ListPositions;

/// <summary>
/// Another system reads the organization's Open and Closed positions, one page at a time (spec 0023, Requirement 3,
/// AC-3). Needs a key with <see cref="IntegrationPermission.ReadPositions"/>; the organization is the key's.
/// </summary>
public sealed record ListIntegrationPositionsQuery(string? PageSize, string? After) : IRequest<IntegrationPage<IntegrationPositionView>>, IIntegrationRequest
{
    public IntegrationPermission Permission => IntegrationPermission.ReadPositions;
}

public sealed class ListIntegrationPositionsQueryValidator : AbstractValidator<ListIntegrationPositionsQuery>
{
    public ListIntegrationPositionsQueryValidator()
    {
        RuleFor(q => q.PageSize).Must(s => IntegrationPaging.TryReadSize(s, out _)).WithMessage(IntegrationPaging.PageSizeInvalid);
        RuleFor(q => q.After).Must(a => a is null || IntegrationCursor.TryReadPosition(a, out _)).WithMessage(IntegrationCursor.Invalid);
    }
}

/// <summary>Reads one page (and one more item to know whether a next page exists), records the call, saves, answers.</summary>
public sealed class ListIntegrationPositionsQueryHandler(
    IIntegrationCaller caller,
    IIntegrationReadRepository reads,
    IIntegrationCallLog callLog,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<ListIntegrationPositionsQuery, IntegrationPage<IntegrationPositionView>>
{
    public async Task<IntegrationPage<IntegrationPositionView>> Handle(ListIntegrationPositionsQuery request, CancellationToken cancellationToken)
    {
        IntegrationPaging.TryReadSize(request.PageSize, out int size);
        (int Year, int Number)? after = IntegrationCursor.TryReadPosition(request.After, out (int Year, int Number) read) ? read : null;
        IReadOnlyList<(IntegrationPositionView View, int Year, int Number)> rows = await reads.PositionsAsync(after, size + 1, cancellationToken);
        var page = rows.Take(size).ToList();
        string? next = rows.Count > size ? IntegrationCursor.ForPosition(page[^1].Year, page[^1].Number) : null;

        DateTimeOffset now = timeProvider.GetUtcNow();
        callLog.Append(new IntegrationCallRecord(Guid.CreateVersion7(now), caller.TenantId!.Value, caller.KeyId!.Value, now, IntegrationList.Positions, null, page.Count));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new IntegrationPage<IntegrationPositionView>([.. page.Select(r => r.View)], next);
    }
}
