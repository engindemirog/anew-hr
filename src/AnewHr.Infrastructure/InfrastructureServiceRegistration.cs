using AnewHr.Application.Common.Localization;
using AnewHr.Application.Common.Security;
using AnewHr.Infrastructure.Localization;
using AnewHr.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AnewHr.Infrastructure;

/// <summary>
/// The seam for external providers: security primitives now; later LLM via Microsoft.Extensions.AI,
/// e-mail, file parsing. LLM provider SDKs may be referenced only from this project (docs/architecture.md, A3).
/// </summary>
public static class InfrastructureServiceRegistration
{
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(AuthSettings.From(configuration));
        services.AddSingleton<IPasswordHasher, AspNetPasswordHasher>();
        services.AddSingleton<ISetupLinkTokenFactory, SetupLinkTokenFactory>();
        services.AddSingleton<ISessionTokenFactory, SessionTokenFactory>();
        services.AddSingleton<IAccessTokenIssuer, JwtAccessTokenIssuer>();
        services.AddSingleton<ITotp, Rfc6238Totp>();
        services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();
        services.AddSingleton<IRecoveryCodeFactory, RecoveryCodeFactory>();
        services.AddSingleton<IQrCodeRenderer, QrCodeSvg>();
        services.AddSingleton<ITextCatalogue, EmbeddedTextCatalogue>();
        return services;
    }
}
