using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// A loopback server that speaks just enough of the PostgreSQL protocol to refuse every connection with one error:
/// it declines encryption requests, reads the start-up message, answers a FATAL ErrorResponse with the given SQLSTATE
/// and text, and hangs up. Lets a test produce codes a real server gives only in rare states (57P03 while starting).
/// </summary>
public sealed class RefusingPostgresServer : IAsyncDisposable
{
    private const int SslRequest = 80877103;
    private const int GssEncRequest = 80877104;

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _accepting;
    private readonly byte[] _error;
    private int _startups;

    public RefusingPostgresServer(string sqlState, string message)
    {
        _error = ErrorResponse(sqlState, message);
        _listener.Start();
        _accepting = AcceptAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>How many start-up messages it refused (the driver may send more than one per open).</summary>
    public int Startups => Volatile.Read(ref _startups);

    public string ConnectionString(string password) =>
        $"Host=127.0.0.1;Port={Port};Database=anewhr;Username=anewhr_app;Password={password};SSL Mode=Disable;Pooling=false";

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token);
                _ = RefuseAsync(client);
            }
        }
        catch (Exception exception) when (_stop.IsCancellationRequested
            && exception is OperationCanceledException or ObjectDisposedException or InvalidOperationException or SocketException)
        {
            // Stopped (backlog B-142): cancelling the token and stopping the listener race to end the accept loop. Under
            // load the loop can reach its next accept after the listener stopped ("Not listening") or while its socket is
            // disposed, instead of seeing the cancellation first; each of these ends it the same way.
        }
    }

    private async Task RefuseAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                byte[] head = new byte[8];
                while (true)
                {
                    await stream.ReadExactlyAsync(head, _stop.Token);
                    int length = BinaryPrimitives.ReadInt32BigEndian(head);
                    int code = BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(4));
                    if (code is SslRequest or GssEncRequest)
                    {
                        await stream.WriteAsync("N"u8.ToArray(), _stop.Token);
                        continue;
                    }

                    await stream.ReadExactlyAsync(new byte[length - 8], _stop.Token);
                    Interlocked.Increment(ref _startups);
                    await stream.WriteAsync(_error, _stop.Token);
                    await stream.FlushAsync(_stop.Token);
                    return;
                }
            }
            catch (Exception exception) when (exception is IOException or OperationCanceledException or EndOfStreamException)
            {
                // The client hung up first: nothing to refuse.
            }
        }
    }

    private static byte[] ErrorResponse(string sqlState, string message)
    {
        var fields = new MemoryStream();
        foreach ((char type, string value) in new[] { ('S', "FATAL"), ('V', "FATAL"), ('C', sqlState), ('M', message) })
        {
            fields.WriteByte((byte)type);
            byte[] text = Encoding.UTF8.GetBytes(value);
            fields.Write(text);
            fields.WriteByte(0);
        }

        fields.WriteByte(0);
        byte[] body = fields.ToArray();
        byte[] frame = new byte[1 + 4 + body.Length];
        frame[0] = (byte)'E';
        BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(1), 4 + body.Length);
        body.CopyTo(frame, 5);
        return frame;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        await _accepting;
        _stop.Dispose();
    }
}
