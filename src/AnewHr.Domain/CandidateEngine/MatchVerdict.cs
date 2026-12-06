namespace AnewHr.Domain.CandidateEngine;

/// <summary>
/// The verdict of one criterion for one application (spec 0016; docs/domain.md, Label): the CV shows the criterion is
/// met, shows it is not met, or does not let anyone tell. Three values, no fourth (Clarify, Three verdicts; B-101).
/// Stored by name; display text comes from resource keys.
/// </summary>
public enum MatchVerdict
{
    Met,
    NotMet,
    Uncertain,
}
