using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Engine;
using FluentValidation;
using Microsoft.Extensions.Logging;

namespace AnewHr.Application.Features.EngineProviders;

/// <summary>
/// What every engine provider set-up change shares (spec 0013, Requirements 1 to 4; S4, S6, S7): the signed-in
/// organization's set-up (tenant filter), the version the screen was loaded with ("changed meanwhile"), the key
/// encrypted for this organization only, and exactly one audit entry per change, saved in the change's transaction.
/// A refused change saves nothing and appends nothing.
/// </summary>
public sealed partial class EngineProviderManagement(
    ICurrentUser currentUser,
    IEngineProviderSetupRepository setups,
    IProviderKeyProtector keyProtector,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<EngineProviderManagement> logger)
{
    public Guid ActorId => currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    public Guid TenantId => currentUser.TenantId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    public IEngineProviderSetupRepository Setups => setups;

    public TimeProvider Clock => timeProvider;

    public Task<EngineProviderSetup?> FindAsync(CancellationToken cancellationToken) => setups.FindAsync(cancellationToken);

    /// <summary>The set-up as the screen last saw it, or "changed meanwhile" (also when it was removed meanwhile).</summary>
    public async Task<EngineProviderSetup> FindCurrentAsync(uint version, CancellationToken cancellationToken)
    {
        EngineProviderSetup setup = await setups.FindAsync(cancellationToken) ?? throw new ConflictException(ConflictException.EngineProviderChanged);
        if (setups.VersionOf(setup) != version)
        {
            throw new ConflictException(ConflictException.EngineProviderChanged);
        }

        return setup;
    }

    public string Protect(ProviderApiKey key) => keyProtector.Protect(key, TenantId);

    public ProviderApiKey? Unprotect(EngineProviderSetup setup) => keyProtector.Unprotect(setup.ProtectedKey, TenantId);

    /// <summary>One entry for a set-up change: the provider and the model only — never the key, nor its last four (AC-8).</summary>
    public void Record(AuditAction action, EngineProviderSetup setup, DateTimeOffset at)
    {
        AuditLogEntry entry = AuditLogEntry.ForEngine(Guid.CreateVersion7(at), TenantId, ActorId, action, at);
        auditLog.Append(entry, AuditEngineDetail.ForSetupChange(entry, setup.Provider, setup.Model));
    }

    /// <summary>One entry for a connection test (an engine call; AC-8), saved on its own after the test.</summary>
    public async Task RecordTestAsync(EngineProviderSetup setup, EngineOutcome outcome, int attempts, TimeSpan duration, string engineVersion)
    {
        DateTimeOffset at = timeProvider.GetUtcNow();
        AuditLogEntry entry = AuditLogEntry.ForEngine(Guid.CreateVersion7(at), TenantId, ActorId, AuditAction.EngineCalled, at);
        auditLog.Append(entry, AuditEngineDetail.ForCall(entry, setup.Provider, setup.Model, EnginePurpose.ConnectionTest, engineVersion, outcome, attempts, duration));
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>The change and its entry, in one transaction; a row changed meanwhile is "changed meanwhile".</summary>
    public async Task SaveAsync(AuditAction action, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConflictException exception) when (exception.Code == ConflictException.Concurrent)
        {
            throw new ConflictException(action == AuditAction.EngineProviderSaved ? ConflictException.EngineProviderExists : ConflictException.EngineProviderChanged);
        }

        // The tenant and the kind of change only: never the key, nor its last four (S7).
        LogChanged(logger, TenantId, action);
    }

    public Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken) =>
        unitOfWork.InTransactionAsync(work, cancellationToken);

    [LoggerMessage(Level = LogLevel.Information, Message = "Engine provider set-up of tenant {TenantId}: {Action}")]
    private static partial void LogChanged(ILogger logger, Guid tenantId, AuditAction action);
}

/// <summary>
/// The input rules of a set-up (spec 0013, Requirement 3, AC-2). Messages are stable codes the web app translates; a
/// refused key is never echoed back, only its field and the code.
/// </summary>
public static class EngineProviderRules
{
    public const string ProviderUnknown = "engine-provider.provider-unknown";
    public const string ModelUnknown = "engine-provider.model-unknown";
    public const string KeyTooShort = "engine-provider.key-too-short";
    public const string KeyTooLong = "engine-provider.key-too-long";
    public const string KeyInvalidCharacters = "engine-provider.key-invalid-characters";

    public static bool TryParseProvider(string? text, out EngineProvider provider)
    {
        provider = default;
        return text is not null && Enum.GetNames<EngineProvider>().Contains(text, StringComparer.Ordinal) && Enum.TryParse(text, out provider);
    }

    public static void Key<T>(IRuleBuilderInitial<T, string> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .Must(k => !string.IsNullOrWhiteSpace(k)).WithMessage("validation.required")
            .Must(k => ProviderKeyRules.LengthOf(k) >= ProviderKeyRules.MinLength).WithMessage(KeyTooShort)
            .Must(k => ProviderKeyRules.LengthOf(k) <= ProviderKeyRules.MaxLength).WithMessage(KeyTooLong)
            .Must(k => !ProviderKeyRules.HoldsInvalidCharacter(k)).WithMessage(KeyInvalidCharacters);
}
