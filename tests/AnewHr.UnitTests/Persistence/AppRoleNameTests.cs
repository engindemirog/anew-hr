using System.Security.Cryptography;
using AnewHr.Persistence.Services;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace AnewHr.UnitTests.Persistence;

/// <summary>
/// Spec 0012 (AC-6): the migration run names the application identity it grants to from configuration, and
/// refuses a name it could not grant to safely before anything changes.
/// </summary>
public sealed class AppRoleNameTests
{
    private const string Owner = "anewhr_owner";

    private static IConfiguration Settings(string? application = null, string? appRole = null) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:AnewHr"] = application,
                ["Database:AppRole"] = appRole,
            })
            .Build();

    [Fact]
    public void AppRole_FromTheApplicationConnection_IsItsUser() =>
        DatabaseRights.ResolveAppRole(Settings(application: "Host=db;Database=anewhr;Username=anewhr_app"), Owner).ShouldBe("anewhr_app");

    [Fact]
    public void AppRole_ExplicitSetting_WinsOverTheConnectionUser() =>
        DatabaseRights.ResolveAppRole(Settings(application: "Host=db;Username=someone_else", appRole: "anewhr_app"), Owner).ShouldBe("anewhr_app");

    [Fact]
    public void AppRole_WithoutConnectionOrSetting_IsRefused() =>
        Should.Throw<DatabaseIdentityException>(() => DatabaseRights.ResolveAppRole(Settings(), Owner))
            .Message.ShouldContain("ConnectionStrings:AnewHr");

    [Theory]
    [InlineData("AnewHr_App")]
    [InlineData("anewhr-app")]
    [InlineData("app\"; DROP TABLE users; --")]
    [InlineData("1app")]
    [InlineData("anewhr app")]
    [InlineData("anewhr_app\n")]
    [InlineData("a234567890123456789012345678901234567890123456789012345678901234")]
    public void AppRole_NotAPlainLowerCaseName_IsRefusedWithoutRepeatingIt(string name)
    {
        DatabaseIdentityException refused = Should.Throw<DatabaseIdentityException>(() => DatabaseRights.ResolveAppRole(Settings(appRole: name), Owner));

        refused.Message.ShouldNotContain(name);
    }

    [Fact]
    public void AppRole_LongestAllowedName_IsAccepted() =>
        DatabaseRights.ResolveAppRole(Settings(appRole: new string('a', 63)), Owner).ShouldBe(new string('a', 63));

    [Fact]
    public void AppRole_SameAsTheOwnerIdentity_IsRefused() =>
        Should.Throw<DatabaseIdentityException>(() =>
            DatabaseRights.ResolveAppRole(Settings(application: $"Host=db;Username={Owner}"), Owner))
            .Message.ShouldContain("must not be the owner identity");

    [Fact]
    public void AppRole_RefusalMessages_HoldNoPassword()
    {
        string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

        DatabaseIdentityException refused = Should.Throw<DatabaseIdentityException>(() =>
            DatabaseRights.ResolveAppRole(Settings(application: $"Host=db;Username={Owner};Password={secret}"), Owner));

        refused.Message.ShouldNotContain(secret);
    }
}
