using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AnewHr.Infrastructure.Webhooks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// Spec 0024: a test certificate authority and one receiver certificate for the synthetic names under
/// <c>example.test</c>, made in memory per test run. The product trusts the root only through <see cref="WebhookTlsTrust"/>.
/// </summary>
public static class WebhookTestCertificates
{
    private static readonly Lazy<(X509Certificate2 Root, X509Certificate2 Receiver)> Made = new(Make);

    public static X509Certificate2 Root => Made.Value.Root;

    public static X509Certificate2 Receiver => Made.Value.Receiver;

    private static (X509Certificate2, X509Certificate2) Make()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        using var rootKey = RSA.Create(2048);
        var rootRequest = new CertificateRequest("CN=Webhook Test Root", rootKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        rootRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        rootRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        rootRequest.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(rootRequest.PublicKey, false));
        using X509Certificate2 rootWithKey = rootRequest.CreateSelfSigned(now.AddDays(-1), now.AddDays(30));

        using var leafKey = RSA.Create(2048);
        var leafRequest = new CertificateRequest("CN=hooks.example.test", leafKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("hooks.example.test");
        names.AddDnsName("*.example.test");
        leafRequest.CertificateExtensions.Add(names.Build());
        leafRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        leafRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        leafRequest.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        leafRequest.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(rootWithKey, true, false));
        using X509Certificate2 leaf = leafRequest.Create(rootWithKey, now.AddDays(-1), now.AddDays(29), RandomNumberGenerator.GetBytes(16));
        using X509Certificate2 leafWithKey = leaf.CopyWithPrivateKey(leafKey);

        // Through PKCS#12 so the server's TLS stack can use the key on every platform.
        X509Certificate2 receiver = X509CertificateLoader.LoadPkcs12(leafWithKey.Export(X509ContentType.Pkcs12), null, X509KeyStorageFlags.Exportable);
        return (X509CertificateLoader.LoadCertificate(rootWithKey.Export(X509ContentType.Cert)), receiver);
    }
}

/// <summary>One request as the receiver saw it: headers and body exactly as sent.</summary>
public sealed record ReceivedWebhook(string Host, string PathAndQuery, IReadOnlyDictionary<string, string> Headers, byte[] Body, DateTimeOffset At)
{
    public string? Header(string name) => Headers.TryGetValue(name, out string? value) ? value : null;

    public string Text => System.Text.Encoding.UTF8.GetString(Body);
}

/// <summary>
/// How the receiver answers one request. With <paramref name="BodyPace"/>, the body is streamed in 16 KB pieces, one per
/// pace, after the headers have gone (VERIFY round 1, F-3: a body that outlasts the attempt).
/// </summary>
public sealed record ReceiverAnswer(int Status = 204, TimeSpan Delay = default, string? Location = null, int BodyBytes = 0, TimeSpan BodyPace = default);

/// <summary>
/// Spec 0024: an HTTPS receiver on a loopback port with the test certificate for <c>*.example.test</c>. It records every
/// request and answers as <see cref="Answer"/> says (by default 204 at once). Synthetic only: nothing leaves the machine.
/// </summary>
public sealed class WebhookReceiver : IAsyncDisposable
{
    private readonly WebApplication _app;

    private WebhookReceiver(WebApplication app) => _app = app;

    public ConcurrentQueue<ReceivedWebhook> Received { get; } = new();

    /// <summary>How the next request is answered; the request is passed in.</summary>
    public Func<ReceivedWebhook, ReceiverAnswer> Answer { get; set; } = _ => new ReceiverAnswer();

    public int Port { get; private set; }

    /// <summary>How many answer bodies were written to the end (a sender that never reads them still lets them be written).</summary>
    public int BodiesWritten => _bodiesWritten;

    private int _bodiesWritten;

    /// <summary>How many answer body bytes the receiver could write before the sender closed the connection.</summary>
    public long BodyBytesSent => Interlocked.Read(ref _bodyBytesSent);

    private long _bodyBytesSent;

    /// <summary>Set when a paced body stopped, written to the end or cut off by the sender.</summary>
    public TaskCompletionSource PacedBodyEnded { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static async Task<WebhookReceiver> StartAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(WebhookTestCertificates.Receiver)));
        WebApplication app = builder.Build();
        var receiver = new WebhookReceiver(app);
        app.Run(receiver.HandleAsync);
        await app.StartAsync(TestContext.Current.CancellationToken);
        receiver.Port = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single()).Port;
        return receiver;
    }

    private async Task HandleAsync(HttpContext context)
    {
        using var body = new MemoryStream();
        await context.Request.Body.CopyToAsync(body, context.RequestAborted);
        var received = new ReceivedWebhook(
            context.Request.Host.Host,
            context.Request.Path + context.Request.QueryString,
            context.Request.Headers.ToDictionary(h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase),
            body.ToArray(),
            DateTimeOffset.UtcNow);
        Received.Enqueue(received);
        ReceiverAnswer answer = Answer(received);
        if (answer.Delay > TimeSpan.Zero)
        {
            try
            {
                await Task.Delay(answer.Delay, context.RequestAborted);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }

        context.Response.StatusCode = answer.Status;
        if (answer.Location is not null)
        {
            context.Response.Headers.Location = answer.Location;
        }

        if (answer.BodyBytes > 0 && answer.BodyPace > TimeSpan.Zero)
        {
            try
            {
                await context.Response.StartAsync(context.RequestAborted);
                byte[] piece = new byte[16 * 1024];
                for (int written = 0; written < answer.BodyBytes; written += piece.Length)
                {
                    await context.Response.Body.WriteAsync(piece, context.RequestAborted);
                    await context.Response.Body.FlushAsync(context.RequestAborted);
                    Interlocked.Add(ref _bodyBytesSent, piece.Length);
                    await Task.Delay(answer.BodyPace, context.RequestAborted);
                }

                Interlocked.Increment(ref _bodiesWritten);
            }
            catch (Exception exception) when (exception is OperationCanceledException or IOException or InvalidOperationException)
            {
            }
            finally
            {
                PacedBodyEnded.TrySetResult();
            }
        }
        else if (answer.BodyBytes > 0)
        {
            try
            {
                await context.Response.Body.WriteAsync(new byte[answer.BodyBytes], context.RequestAborted);
                Interlocked.Increment(ref _bodiesWritten);
            }
            catch (Exception exception) when (exception is OperationCanceledException or IOException)
            {
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync(CancellationToken.None);
        await _app.DisposeAsync();
    }
}

/// <summary>
/// Spec 0024 (plan A-8): the test host's connector. The product hands it the checked address; it records that address and
/// connects to the stub receiver instead when the address is one the test mapped, and refuses every other one — so a
/// test proves which address the product chose without any packet leaving the machine.
/// </summary>
public sealed class MappingWebhookConnector(Func<int> receiverPort) : IWebhookConnector
{
    private readonly ConcurrentDictionary<IPAddress, bool> _mapped = new() { [TestHostResolver.Public] = true };

    public ConcurrentQueue<IPEndPoint> Asked { get; } = new();

    public void Map(IPAddress address) => _mapped[address] = true;

    public async ValueTask<Stream> ConnectAsync(IPEndPoint endPoint, CancellationToken cancellationToken)
    {
        Asked.Enqueue(endPoint);
        if (!_mapped.ContainsKey(endPoint.Address))
        {
            throw new SocketException((int)SocketError.ConnectionRefused);
        }

        return await new SocketWebhookConnector().ConnectAsync(new IPEndPoint(IPAddress.Loopback, receiverPort()), cancellationToken);
    }

    /// <summary>Replaces the product's connector and trusts the test root, in a test host's services.</summary>
    public static Action<IServiceCollection> Install(MappingWebhookConnector connector) => services =>
    {
        services.RemoveAll<IWebhookConnector>();
        services.AddSingleton<IWebhookConnector>(connector);
        services.AddSingleton(new WebhookTlsTrust([WebhookTestCertificates.Root]));
    };
}
