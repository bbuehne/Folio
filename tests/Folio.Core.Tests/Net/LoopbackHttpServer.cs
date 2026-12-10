using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Folio.Core.Tests.Net;

/// <summary>
/// A one-request-per-connection HTTP/1.1 server on a loopback address, answering every request with
/// <c>answer(requestHead)</c> (a complete raw HTTP response). Records each request head and body.
/// </summary>
internal sealed class LoopbackHttpServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly Func<string, string> _answer;
    private readonly CancellationTokenSource _stop = new();
    private readonly List<(string Head, byte[] Body)> _requests = [];

    public LoopbackHttpServer(Func<string, string> answer, IPAddress? address = null, int port = 0)
    {
        _answer = answer;
        _listener = new TcpListener(address ?? IPAddress.Loopback, port);
        _listener.Start();
        _ = Task.Run(LoopAsync);
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public int Requests
    {
        get
        {
            lock (_requests)
            {
                return _requests.Count;
            }
        }
    }

    public (string Head, byte[] Body) Last
    {
        get
        {
            lock (_requests)
            {
                return _requests[^1];
            }
        }
    }

    public static string Response(int status, string body, string headers = "Content-Type: text/plain")
    {
        int length = Encoding.UTF8.GetByteCount(body);
        return $"HTTP/1.1 {status} X\r\n{headers}\r\nContent-Length: {length}\r\nConnection: close\r\n\r\n{body}";
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        _stop.Dispose();
    }

    private async Task LoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }

            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                var received = new List<byte>();
                byte[] buffer = new byte[4096];
                int headEnd;
                while ((headEnd = IndexOfHeadEnd(received)) < 0)
                {
                    int read = await stream.ReadAsync(buffer);
                    if (read == 0)
                    {
                        return;
                    }

                    received.AddRange(buffer.AsSpan(0, read));
                }

                string head = Encoding.ASCII.GetString(received.ToArray(), 0, headEnd);
                int length = ContentLength(head);
                while (received.Count < headEnd + 4 + length)
                {
                    int read = await stream.ReadAsync(buffer);
                    if (read == 0)
                    {
                        break;
                    }

                    received.AddRange(buffer.AsSpan(0, read));
                }

                byte[] body = received.Skip(headEnd + 4).Take(length).ToArray();
                lock (_requests)
                {
                    _requests.Add((head, body));
                }

                await stream.WriteAsync(Encoding.UTF8.GetBytes(_answer(head)));
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException)
            {
            }
        }
    }

    private static int IndexOfHeadEnd(List<byte> bytes)
    {
        for (int i = 0; i + 3 < bytes.Count; i++)
        {
            if (bytes[i] == '\r' && bytes[i + 1] == '\n' && bytes[i + 2] == '\r' && bytes[i + 3] == '\n')
            {
                return i;
            }
        }

        return -1;
    }

    private static int ContentLength(string head)
    {
        foreach (string line in head.Split("\r\n"))
        {
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(line.AsSpan(15).Trim(), System.Globalization.CultureInfo.InvariantCulture, out int length))
            {
                return length;
            }
        }

        return 0;
    }
}
