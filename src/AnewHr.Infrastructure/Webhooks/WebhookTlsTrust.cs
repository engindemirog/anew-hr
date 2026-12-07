using System.Security.Cryptography.X509Certificates;

namespace AnewHr.Infrastructure.Webhooks;

/// <summary>
/// The roots a webhook receiver's certificate must chain to (plan A-8). The product registers none: the system's
/// trusted roots decide and the certificate is checked against the address's host name. Only a test host registers
/// one, with its own test root — the product never validates a certificate with a callback (architecture test).
/// </summary>
public sealed record WebhookTlsTrust(X509Certificate2Collection Roots);
