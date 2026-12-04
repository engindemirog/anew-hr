using AnewHr.Application.Common.Services;
using AnewHr.Persistence.Contexts;
using AnewHr.Persistence.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AnewHr.Persistence;

public static class PersistenceServiceRegistration
{
    public const string ConnectionStringName = "AnewHr";

    public static IServiceCollection AddPersistenceServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<AnewHrDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString(ConnectionStringName)));
        services.AddScoped<IDatabaseHealthProbe, DatabaseHealthProbe>();
        return services;
    }
}
