using System.Net;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AnewHr.IntegrationTests.Support;

/// <summary>Spec 0024: the webhook endpoints API as the web app calls it, on an <see cref="IntegrationInstall"/>, and the rows as stored.</summary>
public sealed class WebhookApi(IntegrationInstall install)
{
    public const string Url = "/api/v1/webhooks";

    public const string Address = "https://hooks.example.test/in?token=QUERYSECRET";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public IntegrationInstall Install => install;

    public TestHostResolver Resolver => install.Factory.Services.GetRequiredService<TestHostResolver>();

    public async Task<ApiResult> RegisterAsync(string? token, string? name = "Warehouse", string? url = Address, string[]? events = null, string? code = null, string email = "ada@acme.test") =>
        await install.Auth.SendAsync(HttpMethod.Post, Url, new { name, url, events = events ?? ["ApplicationCreated", "ApplicationStageChanged"], code = code ?? install.Code(email) }, token);

    /// <summary>Registers as Ada (or <paramref name="email"/>); fails the test if refused. Answers the id and the secret.</summary>
    public async Task<(Guid Id, string Secret)> RegisteredAsync(string name = "Warehouse", string url = Address, string[]? events = null, string email = "ada@acme.test")
    {
        ApiResult registered = await RegisterAsync(await install.TokenAsync(email), name, url, events, email: email);
        registered.Status.ShouldBe(HttpStatusCode.OK, registered.Body);
        return (registered.Json.GetProperty("id").GetGuid(), registered.Json.GetProperty("secret").GetString()!);
    }

    public Task<ApiResult> ListAsync(string? token) => install.Auth.SendAsync(HttpMethod.Get, Url, accessToken: token);

    public Task<ApiResult> DisableAsync(string? token, Guid id) => install.Auth.SendAsync(HttpMethod.Post, $"{Url}/{id}/disable", accessToken: token);

    public Task<ApiResult> DeleteAsync(string? token, Guid id) => install.Auth.SendAsync(HttpMethod.Post, $"{Url}/{id}/delete", accessToken: token);

    public async Task<ApiResult> EnableAsync(string? token, Guid id, string? code = null, string email = "ada@acme.test") =>
        await install.Auth.SendAsync(HttpMethod.Post, $"{Url}/{id}/enable", new { code = code ?? install.Code(email) }, token);

    public Task<ApiResult> DeliveriesAsync(string? token, Guid id) => install.Auth.SendAsync(HttpMethod.Get, $"{Url}/{id}/deliveries", accessToken: token);

    public Task<List<WebhookEndpoint>> EndpointsAsync() =>
        TestTenants.QueryAsync(install.Factory, c => c.WebhookEndpoints.IgnoreQueryFilters().AsNoTracking().OrderBy(e => e.CreatedAt).ThenBy(e => e.Id).ToListAsync(Ct));

    public Task<List<WebhookEndpointChangeRecord>> ChangeRecordsAsync() =>
        TestTenants.QueryAsync(install.Factory, c => c.WebhookEndpointChangeRecords.IgnoreQueryFilters().AsNoTracking().OrderBy(r => r.At).ThenBy(r => r.Id).ToListAsync(Ct));

    public Task<List<WebhookDelivery>> DeliveryRowsAsync() =>
        TestTenants.QueryAsync(install.Factory, c => c.WebhookDeliveries.IgnoreQueryFilters().AsNoTracking().OrderBy(d => d.Id).ToListAsync(Ct));

    public Task<List<WebhookAttemptRecord>> AttemptRecordsAsync() =>
        TestTenants.QueryAsync(install.Factory, c => c.WebhookAttemptRecords.IgnoreQueryFilters().AsNoTracking().OrderBy(r => r.At).ThenBy(r => r.Id).ToListAsync(Ct));
}
