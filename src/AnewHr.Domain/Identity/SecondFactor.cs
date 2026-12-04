using AnewHr.Domain.Common;

namespace AnewHr.Domain.Identity;

/// <summary>
/// A person's authenticator secret, one per user. It is stored only encrypted; it is on once
/// <see cref="EnabledAt"/> is set, and a pending enrolment has none (spec 0004).
/// </summary>
public sealed class SecondFactor : ITenantOwned
{
    private SecondFactor()
    {
        ProtectedSecret = string.Empty;
    }

    public SecondFactor(Guid userId, Guid tenantId, string protectedSecret, DateTimeOffset now)
    {
        UserId = userId;
        TenantId = tenantId;
        ProtectedSecret = protectedSecret;
        CreatedAt = now;
    }

    public Guid UserId { get; private set; }

    public Guid TenantId { get; private set; }

    /// <summary>The secret, encrypted with the installation's secret key; never the readable secret (AC-8).</summary>
    public string ProtectedSecret { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? EnabledAt { get; private set; }

    /// <summary>The newest time step accepted, so a code is accepted only once (AC-4).</summary>
    public long? LastAcceptedStep { get; private set; }

    public bool IsEnabled => EnabledAt is not null;

    /// <summary>
    /// Accepts a step newer than the last accepted one. The reference model of the atomic update in
    /// <c>SecondFactorRepository.TryAcceptStepAsync</c>; a change here is made in both.
    /// </summary>
    public bool TryAcceptStep(long step)
    {
        if (!IsEnabled || LastAcceptedStep >= step)
        {
            return false;
        }

        LastAcceptedStep = step;
        return true;
    }

    /// <summary>Switches a pending enrolment on with its first accepted step (reference model of <c>TryEnableAsync</c>).</summary>
    public bool TryEnable(long step, DateTimeOffset now)
    {
        if (IsEnabled)
        {
            return false;
        }

        EnabledAt = now;
        LastAcceptedStep = step;
        return true;
    }

    /// <summary>Starts the enrolment again with a new secret; only while it is not on.</summary>
    public void Replace(string protectedSecret, DateTimeOffset now)
    {
        if (IsEnabled)
        {
            throw new InvalidOperationException("An enabled second factor is switched off before it is replaced.");
        }

        ProtectedSecret = protectedSecret;
        CreatedAt = now;
        LastAcceptedStep = null;
    }
}
