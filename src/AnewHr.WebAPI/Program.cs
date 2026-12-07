using System.Text.Json.Serialization;
using AnewHr.Application;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Common.Services;
using AnewHr.Infrastructure;
using AnewHr.Infrastructure.Security;
using AnewHr.Infrastructure.Webhooks;
using AnewHr.Persistence;
using AnewHr.Persistence.Services;
using AnewHr.WebAPI.Errors;
using AnewHr.WebAPI.Security;
using AnewHr.WebAPI.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Migrate-only run (spec 0012, ADR-0003): `dotnet AnewHr.WebAPI.dll migrate` applies migrations and the
// application identity's rights as the owner identity, then exits with 0 or 1. The web host is never built,
// so nothing listens and the serving process's configuration need not hold the owner credential.
if (args is ["migrate"])
{
    using ILoggerFactory migrateLogs = LoggerFactory.Create(logging => logging
        .AddConfiguration(builder.Configuration.GetSection("Logging"))
        .AddSimpleConsole());
    return await DatabaseMigrator.RunMigrateOnlyAsync(builder.Configuration, migrateLogs, CancellationToken.None);
}

builder.Services
    .AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ProblemDetailsMapping>();
builder.Services.AddApplicationServices();
builder.Services.AddPersistenceServices(builder.Configuration);
builder.Services.AddInfrastructureServices(builder.Configuration);
builder.Services.AddSingleton<IProductVersionProvider, AssemblyProductVersionProvider>();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<IIntegrationCredential, HttpIntegrationCredential>();

// Spec 0023 (plan A-9): a key sent in the address is dropped before the host logs the request or anything reads it.
builder.Services.AddSingleton<IHttpContextFactory>(services => new KeyAddressScrub(ActivatorUtilities.CreateInstance<DefaultHttpContextFactory>(services)));

// Authentication only reads the access token; access decisions are made in the Application
// pipeline (docs/security.md): a missing or invalid token simply means nobody is signed in.
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<AuthSettings, TimeProvider>((options, auth, timeProvider) =>
    {
        options.MapInboundClaims = false;
        // Spec 0023 (AC-6): the integration API reads no staff token — a person's session never answers there, and its
        // calls are decided from the key alone in the Application pipeline.
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                if (HttpIntegrationCredential.IsIntegrationPath(context.Request.Path))
                {
                    context.NoResult();
                }

                return Task.CompletedTask;
            },
        };
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = AuthSettings.Issuer,
            ValidAudience = AuthSettings.Audience,
            IssuerSigningKey = auth.SigningKey,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            NameClaimType = JwtRegisteredClaimNames.Sub,
            RoleClaimType = JwtAccessTokenIssuer.RoleClaim,
            ClockSkew = TimeSpan.Zero,
            // The injected clock, not the wall clock: tests move time (spec 0002, AC-6).
            LifetimeValidator = (notBefore, expires, _, _) =>
            {
                DateTime now = timeProvider.GetUtcNow().UtcDateTime;
                return (notBefore is null || notBefore <= now) && expires is { } until && now < until;
            },
        };
    });

WebApplication app = builder.Build();

ILoggerFactory loggerFactory = app.Services.GetRequiredService<ILoggerFactory>();

// Spec 0024: the loopback receiver admits https://localhost:{port} as a webhook destination — for a developer's machine
// only. Anywhere else the start is refused, logged once at Critical (the setting's name, never an address), exit 1.
if (app.Services.GetRequiredService<WebhookSettings>().LoopbackReceiverPort is not null && !app.Environment.IsDevelopment())
{
    loggerFactory.CreateLogger("AnewHr.Webhooks").LogCritical("{Setting} is set outside Development; the host does not start.", WebhookSettings.LoopbackReceiverPortKey);
    await app.DisposeAsync();
    return 1;
}

if (app.Configuration.GetValue(DatabaseMigrator.MigrateOnStartupKey, defaultValue: true))
{
    // As the owner identity of ConnectionStrings:AnewHrMigrations only; without it nothing is migrated (spec 0012).
    await DatabaseMigrator.MigrateOnStartupAsync(app.Configuration, loggerFactory, app.Lifetime.ApplicationStopping);
}

// Fail closed (spec 0012, AC-8): an identity holding more than data rights refuses the start, logged once at
// Critical; the process exits with 1 without serving. Disposing the host first flushes that line to the console.
if (!await DatabaseIdentityCheck.EnsureLeastPrivilegeAsync(
    app.Configuration,
    loggerFactory,
    app.Services.GetRequiredService<DatabaseConnectRetry>(),
    app.Lifetime.ApplicationStopping))
{
    await app.DisposeAsync();
    return 1;
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.MapControllers();

await app.RunAsync();
return 0;

public partial class Program;
