using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Integrations;
using AnewHr.Application.Common.Localization;
using AnewHr.Application.Common.Security;
using AnewHr.Infrastructure.Documents;
using AnewHr.Infrastructure.Engine;
using AnewHr.Infrastructure.Localization;
using AnewHr.Infrastructure.Security;
using AnewHr.Infrastructure.Webhooks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AnewHr.Infrastructure;

/// <summary>
/// The seam for external providers: security primitives, the engine provider adapters (spec 0013) behind
/// Microsoft.Extensions.AI; CV text extraction and sealing (spec 0015); later e-mail. LLM provider SDKs may be referenced only from
/// <c>AnewHr.Infrastructure.Engine</c> (docs/architecture.md, A3).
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
        services.AddSingleton<IBundledTexts, EmbeddedBundledTexts>();
        services.AddSingleton<IProviderKeyProtector, AesGcmProviderKeyProtector>();
        services.AddSingleton<IIntegrationKeyHasher, Sha256IntegrationKeyHasher>();

        // Spec 0024: webhook destinations are judged on every resolution; the sender owns its handler (no factory client,
        // so no logging handler, plan A-10) and connects only to a checked address.
        WebhookSettings webhooks = WebhookSettings.From(configuration);
        services.AddSingleton(webhooks);
        services.AddSingleton(new WebhookDevelopmentReceiver(webhooks.LoopbackReceiverPort));
        services.AddSingleton<IHostResolver, DnsHostResolver>();
        services.AddSingleton<WebhookDestinations>();
        services.AddSingleton<IWebhookConnector, SocketWebhookConnector>();
        services.AddSingleton<IWebhookSender>(sp => new HttpWebhookSender(sp.GetRequiredService<WebhookDestinations>(), sp.GetRequiredService<IWebhookConnector>(), sp.GetService<WebhookTlsTrust>()));
        services.AddSingleton<IWebhookSecretSealer, AesGcmWebhookSecretSealer>();
        services.AddSingleton<WebhookDispatcher>();
        if (webhooks.WorkerEnabled)
        {
            services.AddHostedService<WebhookWorker>();
        }

        // Spec 0015: CV files are read with managed code only and sealed under a subkey of Auth:SecretKey.
        services.AddSingleton<ICvTextExtractor, CvTextExtractor>();
        services.AddSingleton<ICvSealer, AesGcmCvSealer>();
        services.AddSingleton<IMatchEvidenceSealer, AesGcmMatchEvidenceSealer>();
        services.AddSingleton<IKitSuggestionSealer, AesGcmKitSuggestionSealer>();

        // Spec 0013: one HttpClient for the provider, with no logging handler (a request line can carry nothing
        // secret, but nothing is logged at all) and no HttpClient timeout of its own (the SDK and the gateway bound
        // every call). Tests replace its primary handler with one that refuses every request (AC-9).
        services.AddHttpClient(AnthropicProviderAdapter.HttpClientName)
            .ConfigureHttpClient(client => client.Timeout = Timeout.InfiniteTimeSpan)
            .RemoveAllLoggers();
        services.AddSingleton<IEngineProviderAdapter, AnthropicProviderAdapter>();
        return services;
    }
}
