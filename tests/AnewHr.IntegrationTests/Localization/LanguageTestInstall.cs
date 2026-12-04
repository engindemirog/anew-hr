using AnewHr.Domain.Identity;
using AnewHr.IntegrationTests.Support;

namespace AnewHr.IntegrationTests.Localization;

/// <summary>A set-up installation and its Administrator, signed in through the second factor.</summary>
internal sealed record LanguageTestInstall(AnewHrApiFactory Factory, AuthApi Api, string Admin, Guid TenantId) : IAsyncDisposable
{
    public static async Task<LanguageTestInstall> CreateAsync(string connectionString)
    {
        var factory = new AnewHrApiFactory(connectionString, migrate: true);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();
        string admin = (await api.SignInFullyAsync("ada@acme.test")).AccessToken;
        return new LanguageTestInstall(factory, api, admin, await TestTenants.SetupTenantIdAsync(factory));
    }

    /// <summary>A colleague of the given role, signed in (through the second factor where it is mandatory).</summary>
    public async Task<string> SignedInAsync(string email, Role role)
    {
        await TestTenants.AddUserAsync(Factory, TenantId, email, email, role);
        return (await Api.SignInFullyAsync(email)).AccessToken;
    }

    public ValueTask DisposeAsync() => Factory.DisposeAsync();
}
