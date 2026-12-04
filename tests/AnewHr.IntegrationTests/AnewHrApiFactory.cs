using AnewHr.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AnewHr.IntegrationTests;

public sealed class AnewHrApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Production behaviour for error responses: no developer exception page.
        builder.UseEnvironment("Production");
        builder.UseSetting($"ConnectionStrings:{PersistenceServiceRegistration.ConnectionStringName}", connectionString);
    }
}
