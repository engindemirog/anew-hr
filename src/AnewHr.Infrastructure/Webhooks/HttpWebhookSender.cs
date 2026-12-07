using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using AnewHr.Application.Common.Integrations;
using AnewHr.Domain.Integrations;

namespace AnewHr.Infrastructure.Webhooks;

/// <summary>
/// The one way the product calls a webhook receiver (spec 0024, Clarify, The address and Delivery; AC-2, AC-5, AC-9).
/// It owns its handler — no <c>IHttpClientFactory</c> client, so no logging handler can be added to it (plan A-10) —
/// and the handler:
/// <list type="bullet">
/// <item>uses no proxy (a proxy would connect to the name itself, after the check) and follows no redirect;</item>
/// <item>connects in <see cref="SocketsHttpHandler.ConnectCallback"/>: the host is resolved again, <b>every</b> address
/// is checked by <see cref="WebhookDestinations"/>, and the connection goes to a checked <see cref="IPAddress"/> — there
/// is no second resolution to race (DNS rebinding); a refused destination ends the attempt as
/// <see cref="WebhookOutcome.AddressNotAllowed"/>;</item>
/// <item>validates the certificate against the address's host name (the system's roots, or the test host's
/// <see cref="WebhookTlsTrust"/>); never a validation callback;</item>
/// <item>bounds connecting to 5 s and the attempt to 10 s, reads at most 16 KB of answer headers and never the body
/// (no drain, no reuse of the connection), sends no trace header.</item>
/// </list>
/// </summary>
public sealed class HttpWebhookSender : IWebhookSender, IDisposable
{
    private const string UserAgent = "AnewHr-Webhooks/1";

    private readonly HttpMessageInvoker _invoker;

    public HttpWebhookSender(WebhookDestinations destinations, IWebhookConnector connector, WebhookTlsTrust? trust = null) =>
        _invoker = new HttpMessageInvoker(CreateHandler(destinations, connector, trust), disposeHandler: true);

    /// <summary>
    /// The sender's one handler (its values are pinned by a unit test: review round 1, L-3 / VERIFY round 1, F-1 — with
    /// a proxy, the connect callback would judge the proxy's address and the proxy would resolve the receiver itself).
    /// </summary>
    internal static SocketsHttpHandler CreateHandler(WebhookDestinations destinations, IWebhookConnector connector, WebhookTlsTrust? trust)
    {
        ArgumentNullException.ThrowIfNull(destinations);
        ArgumentNullException.ThrowIfNull(connector);
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = IWebhookSender.ConnectTimeout,
            MaxResponseHeadersLength = 16,
            MaxResponseDrainSize = 0,
            ResponseDrainTimeout = TimeSpan.Zero,
            PooledConnectionLifetime = TimeSpan.Zero,
            PooledConnectionIdleTimeout = TimeSpan.Zero,
            ActivityHeadersPropagator = null,
            ConnectCallback = async (context, cancellationToken) =>
            {
                DnsEndPoint target = context.DnsEndPoint;
                DestinationCheck check = await destinations.CheckAsync(target.Host, target.Port, cancellationToken);
                if (check.Verdict != DestinationVerdict.Allowed)
                {
                    throw new DestinationRefusedException();
                }

                SocketException? last = null;
                foreach (IPAddress address in check.Addresses)
                {
                    try
                    {
                        return await connector.ConnectAsync(new IPEndPoint(address, target.Port), cancellationToken);
                    }
                    catch (SocketException exception)
                    {
                        last = exception;
                    }
                }

                throw last ?? new SocketException((int)SocketError.HostUnreachable);
            },
        };
        if (trust is not null)
        {
            handler.SslOptions.CertificateChainPolicy = new X509ChainPolicy
            {
                TrustMode = X509ChainTrustMode.CustomRootTrust,
                RevocationMode = X509RevocationMode.NoCheck,
            };
            handler.SslOptions.CertificateChainPolicy.CustomTrustStore.AddRange(trust.Roots);
        }

        return handler;
    }

    public async Task<WebhookSendResult> SendAsync(WebhookRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var watch = Stopwatch.StartNew();
        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bounded.CancelAfter(IWebhookSender.AttemptTimeout);
        using var message = new HttpRequestMessage(HttpMethod.Post, request.Address.Uri)
        {
            Version = HttpVersion.Version11,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = new ReadOnlyMemoryContent(request.Body),
        };
        message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        message.Headers.ConnectionClose = true;
        message.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        message.Headers.TryAddWithoutValidation(WebhookRequest.EventIdHeader, request.EventId.ToString("D"));
        message.Headers.TryAddWithoutValidation(WebhookRequest.TimestampHeader, request.Timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture));
        message.Headers.TryAddWithoutValidation(WebhookRequest.SignatureHeader, request.Signature);
        try
        {
            // The answer's headers only: the body is never read, and disposing it drains nothing (MaxResponseDrainSize 0).
            using HttpResponseMessage response = await _invoker.SendAsync(message, bounded.Token);
            int status = (int)response.StatusCode;
            WebhookOutcome outcome = status switch
            {
                >= 200 and < 300 => WebhookOutcome.Delivered,
                >= 300 and < 400 => WebhookOutcome.RedirectNotFollowed,
                _ => WebhookOutcome.HttpStatus,
            };
            return Result(outcome, status, watch);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Result(WebhookOutcome.TimedOut, null, watch);
        }
        catch (HttpRequestException exception) when (!cancellationToken.IsCancellationRequested)
        {
            return Result(OutcomeOf(exception), null, watch);
        }
    }

    /// <summary>The failure's kind only: nothing of the exception (which may name the host) is kept or logged.</summary>
    private static WebhookOutcome OutcomeOf(HttpRequestException exception)
    {
        for (Exception? inner = exception; inner is not null; inner = inner.InnerException)
        {
            switch (inner)
            {
                case DestinationRefusedException:
                    return WebhookOutcome.AddressNotAllowed;
                case AuthenticationException:
                    return WebhookOutcome.TlsFailed;
                case OperationCanceledException or TimeoutException:
                    return WebhookOutcome.TimedOut;
            }
        }

        return exception.HttpRequestError == HttpRequestError.SecureConnectionError ? WebhookOutcome.TlsFailed : WebhookOutcome.ConnectionFailed;
    }

    private static WebhookSendResult Result(WebhookOutcome outcome, int? status, Stopwatch watch) =>
        new(outcome, status, (int)Math.Min(int.MaxValue, watch.ElapsedMilliseconds));

    public void Dispose() => _invoker.Dispose();

    /// <summary>The destination was refused at the attempt; carries no address.</summary>
    private sealed class DestinationRefusedException() : Exception("The webhook destination is not allowed.");
}
