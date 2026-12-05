namespace AnewHr.Domain.Recruiting;

/// <summary>
/// The candidate's KVKK explicit consent (spec 0010, Clarify, Consent; S3). It gates the talent pool
/// (BR-07), never an application. Intake records <see cref="Given"/> or <see cref="NotGiven"/>; afterwards
/// NotGiven → Given, Given → Withdrawn and Withdrawn → Given.
/// </summary>
public enum ConsentStatus
{
    NotGiven,
    Given,
    Withdrawn,
}
