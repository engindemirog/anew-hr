using Microsoft.Extensions.DependencyInjection;

namespace AnewHr.Infrastructure;

/// <summary>
/// The seam for external providers (LLM via Microsoft.Extensions.AI, e-mail, file parsing).
/// LLM provider SDKs may be referenced only from this project (docs/architecture.md, A3).
/// </summary>
public static class InfrastructureServiceRegistration
{
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services) => services;
}
