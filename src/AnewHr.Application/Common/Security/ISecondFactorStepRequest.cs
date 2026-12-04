using AnewHr.Domain.Identity;

namespace AnewHr.Application.Common.Security;

/// <summary>
/// Marks a secured request as reachable while a session is still pending (spec 0004, Requirements
/// 1–2): the code step, enrolment and sign-out. Every other request is refused until the session is
/// complete. A complete session reaches it as any secured request.
/// </summary>
public interface ISecondFactorStepRequest
{
    /// <summary>The pending stages this request may be sent in.</summary>
    SessionStage[] PendingStages { get; }
}
