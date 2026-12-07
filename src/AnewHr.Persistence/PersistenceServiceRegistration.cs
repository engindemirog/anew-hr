using AnewHr.Application.Common.Integrations;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Services;
using AnewHr.Persistence.Contexts;
using AnewHr.Persistence.Repositories;
using AnewHr.Persistence.Services;
using AnewHr.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AnewHr.Persistence;

public static class PersistenceServiceRegistration
{
    public const string ConnectionStringName = "AnewHr";

    /// <summary>The owner identity, used only by the migration run (spec 0012, ADR-0003); the product serves with <see cref="ConnectionStringName"/>.</summary>
    public const string MigrationsConnectionStringName = "AnewHrMigrations";

    public static IServiceCollection AddPersistenceServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<AnewHrDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString(ConnectionStringName)).UseSnakeCaseNamingConvention());
        services.TryAddSingleton(DatabaseConnectRetry.Default);
        services.AddScoped<IDatabaseHealthProbe, DatabaseHealthProbe>();
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ISessionRepository, SessionRepository>();
        services.AddScoped<ISecondFactorRepository, SecondFactorRepository>();
        services.AddScoped<ISignInThrottleRepository, SignInThrottleRepository>();
        services.AddScoped<ISignInDirectory, SignInDirectory>();
        services.AddScoped<ISetupLinkRepository, SetupLinkRepository>();
        services.AddScoped<ISetupLinkDirectory, SetupLinkDirectory>();
        services.AddScoped<IUserChangeLog, UserChangeLog>();
        services.AddScoped<IAdministratorGuard, AdministratorGuard>();
        services.AddScoped<ILanguageRepository, LanguageRepository>();
        services.AddScoped<ITranslationRepository, TranslationRepository>();
        services.AddScoped<IPublicLanguageDirectory, PublicLanguageDirectory>();
        services.AddScoped<IPositionRepository, PositionRepository>();
        services.AddScoped<IPositionNumberAllocator, PositionNumberAllocator>();
        services.AddScoped<IPositionChangeLog, PositionChangeLog>();
        services.AddScoped<ICriterionChangeLog, CriterionChangeLog>();
        services.AddScoped<IStaffDirectory, StaffDirectory>();
        services.AddScoped<ICandidateRepository, CandidateRepository>();
        services.AddScoped<ICandidateNumberAllocator, CandidateNumberAllocator>();
        services.AddScoped<ICandidateChangeLog, CandidateChangeLog>();
        services.AddScoped<IApplicationRepository, ApplicationRepository>();
        services.AddScoped<IApplicationChangeLog, ApplicationChangeLog>();
        services.AddScoped<IPipelineRepository, PipelineRepository>();
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddScoped<IEngineProviderSetupRepository, EngineProviderSetupRepository>();
        services.AddScoped<ICriteriaSuggestionRepository, CriteriaSuggestionRepository>();
        services.AddScoped<ISuggestionDecisionLog, SuggestionDecisionLog>();
        services.AddScoped<ICandidateCvRepository, CandidateCvRepository>();
        services.AddScoped<ICandidateCvLog, CandidateCvLog>();
        services.AddScoped<IMatchAssessmentRepository, MatchAssessmentRepository>();
        services.AddScoped<IMatchSubjectReader, MatchSubjectReader>();
        services.AddScoped<IInterviewKitRepository, InterviewKitRepository>();
        services.AddScoped<IIntegrationKeyDirectory, IntegrationKeyDirectory>();
        services.AddScoped<IIntegrationKeyRepository, IntegrationKeyRepository>();
        services.AddScoped<IIntegrationReadRepository, IntegrationReadRepository>();
        services.AddScoped<IIntegrationKeyChangeLog, IntegrationKeyChangeLog>();
        services.AddScoped<IIntegrationCallLog, IntegrationCallLog>();
        services.AddScoped<IWebhookEndpointRepository, WebhookEndpointRepository>();
        services.AddScoped<IWebhookEndpointChangeLog, WebhookEndpointChangeLog>();
        services.AddScoped<IWebhookOutbox, WebhookOutbox>();
        services.AddScoped<IWebhookDeliveryLogReader, WebhookDeliveryLogReader>();
        services.AddScoped<IWebhookDeliveryDirectory, WebhookDeliveryDirectory>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        return services;
    }
}
