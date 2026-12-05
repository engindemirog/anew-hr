using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.Applications;

/// <summary>
/// One application as every screening view shows it, for every role, HR included (spec 0010, Clarify,
/// Masking; BR-04, S2): the application's id, the candidate's business id, the stage, the masked flag and the
/// applied time. Nothing else: no name, no contact data. The server leaves them out; the screen does not merely
/// hide them. <c>MaskedViewTests</c> keeps it that way. Later, the engine's prompt is built from this view only.
/// </summary>
public sealed record MaskedApplicationView(Guid Id, string CandidateBusinessId, ApplicationStage Stage, bool Masked, DateTimeOffset AppliedAt);

/// <summary>One application on the candidate's record (HR only): the position's id, business id and title, the stage and the applied time.</summary>
public sealed record CandidateApplication(Guid Id, Guid PositionId, string PositionBusinessId, string PositionTitle, ApplicationStage Stage, DateTimeOffset AppliedAt);
