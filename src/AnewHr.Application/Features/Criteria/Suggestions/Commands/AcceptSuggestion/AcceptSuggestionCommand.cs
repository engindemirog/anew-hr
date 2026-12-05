using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Criteria.Suggestions.Commands.AcceptSuggestion;

/// <summary>
/// HR accepts a suggestion (spec 0014, Requirement 5): as suggested when no text, type and note are sent, or as edited
/// ("Edit and accept") when all three are, under spec 0009's field rules. <see cref="Version"/> is the position's
/// version the screen was loaded with, as for every criteria change.
/// </summary>
public sealed record AcceptSuggestionCommand(Guid PositionId, Guid SuggestionId, string? Text, string? Type, string? Note, uint Version)
    : IRequest<AcceptedSuggestion>, ISecuredRequest, ICriterionContent
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    /// <summary>Any of the three sent means the person edited it: all three are then checked.</summary>
    public bool IsEdited => Text is not null || Type is not null || Note is not null;

    string ICriterionContent.Text => Text ?? string.Empty;

    string ICriterionContent.Type => Type ?? string.Empty;

    string ICriterionContent.Note => Note ?? string.Empty;

    /// <summary>The edited text and note are HR's content: never printed (docs/security.md, Logs).</summary>
    public override string ToString() => $"{nameof(AcceptSuggestionCommand)} {{ PositionId = {PositionId}, SuggestionId = {SuggestionId}, Edited = {IsEdited} }}";
}

public sealed class AcceptSuggestionCommandValidator : AbstractValidator<AcceptSuggestionCommand>
{
    public AcceptSuggestionCommandValidator() => When(c => c.IsEdited, () => CriterionContentRules.Apply(this));
}

public sealed class AcceptSuggestionCommandHandler(CriteriaSuggestionManagement management)
    : IRequestHandler<AcceptSuggestionCommand, AcceptedSuggestion>
{
    public Task<AcceptedSuggestion> Handle(AcceptSuggestionCommand request, CancellationToken cancellationToken) =>
        management.AcceptAsync(
            request.PositionId,
            request.SuggestionId,
            request.IsEdited ? new CriterionEdit(request.Text!, CriterionContentRules.ParseType(request.Type!), request.Note!) : null,
            request.Version,
            cancellationToken);
}
