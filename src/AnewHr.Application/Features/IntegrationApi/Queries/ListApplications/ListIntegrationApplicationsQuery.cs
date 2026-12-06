using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using FluentValidation;
using NArchitecture.Core.Mediator;
using ValidationException = NArchitecture.Core.CrossCuttingConcerns.Exception.Types.ValidationException;
using ValidationExceptionModel = NArchitecture.Core.CrossCuttingConcerns.Exception.Types.ValidationExceptionModel;

namespace AnewHr.Application.Features.IntegrationApi.Queries.ListApplications;

/// <summary>
/// Another system reads one Open or Closed position's applications, masked, one page at a time (spec 0023,
/// Requirement 4, AC-4). Needs a key with <see cref="IntegrationPermission.ReadApplications"/>; the position is looked
/// up inside the key's organization only, so a Draft, an unknown and another organization's position are not found alike.
/// </summary>
public sealed record ListIntegrationApplicationsQuery(string PositionBusinessId, string? PageSize, string? After)
    : IRequest<IntegrationPage<IntegrationApplicationView>>, IIntegrationRequest
{
    public IntegrationPermission Permission => IntegrationPermission.ReadApplications;
}

public sealed class ListIntegrationApplicationsQueryValidator : AbstractValidator<ListIntegrationApplicationsQuery>
{
    public ListIntegrationApplicationsQueryValidator()
    {
        RuleFor(q => q.PageSize).Must(s => IntegrationPaging.TryReadSize(s, out _)).WithMessage(IntegrationPaging.PageSizeInvalid);
        RuleFor(q => q.After).Must(a => a is null || IntegrationCursor.TryReadApplication(a, out _)).WithMessage(IntegrationCursor.Invalid);
    }
}

/// <summary>
/// In order: the position (404 when not Open or Closed in the key's organization); a marker issued for another position's
/// list is refused (400, as a malformed one); the clock once (the retention day); one page and one more item; the call
/// record saved — only then the page is answered (a save failure sends no data).
/// </summary>
public sealed class ListIntegrationApplicationsQueryHandler(
    IIntegrationCaller caller,
    IIntegrationReadRepository reads,
    IIntegrationCallLog callLog,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<ListIntegrationApplicationsQuery, IntegrationPage<IntegrationApplicationView>>
{
    public async Task<IntegrationPage<IntegrationApplicationView>> Handle(ListIntegrationApplicationsQuery request, CancellationToken cancellationToken)
    {
        IntegrationPositionRef position = await reads.FindPositionAsync(request.PositionBusinessId ?? string.Empty, cancellationToken) ?? throw new NotFoundException();
        (DateTimeOffset AppliedAt, Guid Id)? after = null;
        if (request.After is not null)
        {
            if (!IntegrationCursor.TryReadApplication(request.After, out (string PositionBusinessId, DateTimeOffset AppliedAt, Guid Id) read)
                || !string.Equals(read.PositionBusinessId, position.BusinessId, StringComparison.Ordinal))
            {
                throw new ValidationException([new ValidationExceptionModel { Property = nameof(request.After), Errors = [IntegrationCursor.Invalid] }]);
            }

            after = (read.AppliedAt, read.Id);
        }

        IntegrationPaging.TryReadSize(request.PageSize, out int size);
        DateTimeOffset now = timeProvider.GetUtcNow();
        IReadOnlyList<IntegrationApplicationRow> rows = await reads.ApplicationsAsync(position.Id, DateOnly.FromDateTime(now.UtcDateTime), after, size + 1, cancellationToken);
        var page = rows.Take(size).ToList();
        string? next = rows.Count > size ? IntegrationCursor.ForApplication(position.BusinessId, page[^1].AppliedAt, page[^1].Id) : null;

        callLog.Append(new IntegrationCallRecord(Guid.CreateVersion7(now), caller.TenantId!.Value, caller.KeyId!.Value, now, IntegrationList.Applications, position.Id, page.Count));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new IntegrationPage<IntegrationApplicationView>([.. page.Select(r => r.View)], next);
    }
}
