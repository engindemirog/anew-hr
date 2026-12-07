namespace AnewHr.Application.Common.Errors;

/// <summary>
/// A webhook address refused by its destination (spec 0024, AC-2): not a public internet address, or a host that could not
/// be found. Carries the reason's code only — never the address.
/// </summary>
public sealed class WebhookAddressRefusedException(string code) : Exception(code)
{
    public const string NotAllowed = "webhooks.address-not-allowed";
    public const string HostNotFound = "webhooks.host-not-found";

    public string Code { get; } = code;
}
