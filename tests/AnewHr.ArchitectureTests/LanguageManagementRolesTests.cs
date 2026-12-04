using System.Runtime.CompilerServices;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Me.Commands.SetMyLanguage;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0006, AC-1, plan A-2 (the pattern of <see cref="UserManagementRolesTests"/>): every
/// language-management request is for Administrators only, except the two public queries Setup and
/// Sign in need; a person's own language is for any signed-in role.
/// </summary>
public sealed class LanguageManagementRolesTests
{
    private const string LocalizationFeature = "AnewHr.Application.Features.Localization";
    private static readonly string[] PublicQueries = ["ListLanguagesQuery", "GetTextsQuery"];

    private static IReadOnlyList<Type> LocalizationRequests() =>
        ApplicationAssembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.Namespace?.StartsWith(LocalizationFeature, StringComparison.Ordinal) == true)
            .Where(t => typeof(IBaseRequest).IsAssignableFrom(t))
            .ToList();

    [Fact]
    public void Every_language_management_request_declares_exactly_the_administrator_role()
    {
        var declared = LocalizationRequests().Where(t => !PublicQueries.Contains(t.Name)).ToDictionary(
            t => t.Name,
            t => RuntimeHelpers.GetUninitializedObject(t) is ISecuredRequest secured ? secured.Roles : null);

        declared.Where(d => d.Value is null).Select(d => d.Key).ShouldBeEmpty("a language-management request is never anonymous");
        declared.Where(d => d.Value is not [Roles.Admin]).Select(d => d.Key).ShouldBeEmpty("each declares exactly Roles.Admin");
    }

    [Fact]
    public void Only_the_two_public_queries_are_anonymous_and_they_declare_no_roles()
    {
        LocalizationRequests().Where(t => typeof(IAnonymousRequest).IsAssignableFrom(t)).Select(t => t.Name).ShouldBe(PublicQueries, ignoreOrder: true);
        LocalizationRequests().Where(t => PublicQueries.Contains(t.Name)).ShouldAllBe(t => !typeof(ISecuredRequest).IsAssignableFrom(t));
    }

    [Fact]
    public void A_persons_own_language_is_for_every_signed_in_role() =>
        new SetMyLanguageCommand("de").Roles.ShouldBe(Roles.AnySignedIn);

    [Fact]
    public void The_scan_sees_every_language_request()
    {
        LocalizationRequests().Select(t => t.Name).ShouldBe(
            ["AddLanguageCommand", "MakeDefaultCommand", "RemoveLanguageCommand", "SetTranslationCommand", "GetLanguageOverviewQuery", "GetTextsQuery", "GetTranslationsQuery", "ListLanguagesQuery"],
            ignoreOrder: true);
    }
}
