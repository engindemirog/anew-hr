namespace AnewHr.Domain.Recruiting;

/// <summary>
/// The stage of an application (docs/domain.md, Stage). Spec 0010 only ever sets <see cref="Screening"/>,
/// by a human, when the application is added; changing a stage is BR-01's later spec (backlog B-61).
/// </summary>
public enum ApplicationStage
{
    Screening,
    Interview,
    Offer,
    Outcome,
}
