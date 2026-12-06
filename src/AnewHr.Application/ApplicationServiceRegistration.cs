using System.Reflection;
using AnewHr.Application.Common.Security;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NArchitecture.Core.Application.Pipelines.Validation;
using NArchitecture.Core.Mediator.DependencyInjection;

namespace AnewHr.Application;

public static class ApplicationServiceRegistration
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        Assembly assembly = Assembly.GetExecutingAssembly();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IIntegrationRateLimiter, IntegrationRateLimiter>();
        services.AddScoped<IntegrationCaller>();
        services.AddScoped<IIntegrationCaller>(provider => provider.GetRequiredService<IntegrationCaller>());
        services.AddHttpContextAccessor();
        services.AddScoped<Features.Users.UserAdministration>();
        services.AddScoped<Features.Positions.Rules.PositionVisibility>();
        services.AddScoped<Features.Positions.PositionManagement>();
        services.AddScoped<Features.Criteria.CriteriaManagement>();
        services.AddScoped<Features.Criteria.Suggestions.CriteriaSuggestionManagement>();
        services.AddScoped<Features.Candidates.CandidateManagement>();
        services.AddScoped<Features.CandidateCvs.CvAttachment>();
        services.AddScoped<Features.CandidateCvs.CvReading>();
        services.AddScoped<Features.CandidateCvs.IMaskedCvTextReader>(provider => provider.GetRequiredService<Features.CandidateCvs.CvReading>());
        services.AddScoped<Features.MatchAssessments.IAskerLanguage, Features.MatchAssessments.AskerLanguage>();
        services.AddScoped<Common.Localization.IProductTexts, Features.Localization.ProductTexts>();
        services.AddScoped<Features.MatchAssessments.MatchAssessmentRun>();
        services.AddScoped<Features.MatchAssessments.MatchHumanVerdicts>();
        services.AddScoped<Features.MatchAssessments.MatchAssessmentReading>();
        services.AddScoped<Features.InterviewKits.SuggestQuestionsFlow>();
        services.AddScoped<Features.InterviewKits.InterviewKitEditing>();
        services.AddScoped<Features.InterviewKits.InterviewScorecards>();
        services.AddScoped<Features.InterviewKits.InterviewKitReading>();
        services.AddScoped<Features.MatchAssessments.MatchComparison>();
        services.AddScoped<Features.CandidateSummaries.CandidateSummaryReading>();
        services.TryAddSingleton(Common.Documents.CvLimits.Default);
        services.AddScoped<Features.Pipeline.ApplicationViews>();
        services.AddScoped<Features.Pipeline.PipelineDecisions>();
        services.AddScoped<Features.EngineProviders.EngineProviderManagement>();
        services.AddScoped<Common.Engine.IEngineGateway, Common.Engine.EngineGateway>();
        services.AddValidatorsFromAssembly(assembly);
        services.AddMediator(configuration =>
        {
            configuration.RegisterServicesFromAssembly(assembly);
            // Access first: an unauthenticated caller learns nothing from validation messages. Spec 0023: the integration
            // key is checked before everything else, its limit and permission included (401 → 429 → 403, then 400).
            configuration.AddOpenBehavior(typeof(IntegrationRequestAuthorizationBehavior<,>));
            configuration.AddOpenBehavior(typeof(SecuredRequestAuthorizationBehavior<,>));
            configuration.AddOpenBehavior(typeof(RequestValidationBehavior<,>));
        });
        return services;
    }
}
