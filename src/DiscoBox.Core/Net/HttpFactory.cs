using System.Net.Sockets;
using System.Text;

namespace DiscoBox.Core.Net;

public static class HttpFactory
{
    public static HttpClient Create(ProxyEndpoint? proxy, int timeoutSeconds = 20)
    {
        // tried HttpClientHandler first, no socks5 support there, keeping SocketsHttpHandler
        var handler = new SocketsHttpHandler
        {
            ConnectTimeout = TimeSpan.FromSeconds(timeoutSeconds),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            UseCookies = false,
            AllowAutoRedirect = true,
        };

        if (proxy is not null)
        {
            if (proxy.IsSocks)
            {
                handler.ConnectCallback = async (context, token) =>
                {
                    var stream = await Socks5.ConnectAsync(
                        proxy.Host, proxy.Port,
                        context.DnsEndPoint.Host, context.DnsEndPoint.Port,
                        proxy.User, proxy.Password, token);
                    return stream;
                };
            }
            else
            {
                // some residential gateways reject a bare CONNECT waiting for the
                // 407 challenge (WebProxy flow) with 400/405/501 on a good share
                // of nodes; preemptive Proxy-Authorization (curl-style) passes,
                // so the tunnel is hand-rolled with credentials upfront
                // tried pooling one HttpClient per proxy endpoint: saves nothing
                // on CONNECT-heavy traffic, keeping per-request clients
                handler.ConnectCallback = (context, token) => HttpConnectAsync(
                    proxy, context.DnsEndPoint.Host, context.DnsEndPoint.Port, token);
            }
        }

        return new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(timeoutSeconds),
        };
    }

    public static HttpClient CreateDirect(int timeoutSeconds = 20) => Create(null, timeoutSeconds);

    private static async ValueTask<Stream> HttpConnectAsync(
        ProxyEndpoint proxy, string host, int port, CancellationToken ct)
    {
        var client = new TcpClient();
        try
        {
            await client.ConnectAsync(proxy.Host, proxy.Port, ct);
            var stream = client.GetStream();

            var request = new StringBuilder();
            request.Append("CONNECT ").Append(host).Append(':').Append(port).Append(" HTTP/1.1\r\n");
            request.Append("Host: ").Append(host).Append(':').Append(port).Append("\r\n");
            if (proxy.User is not null)
            {
                var credentials = Convert.ToBase64String(
                    Encoding.UTF8.GetBytes($"{proxy.User}:{proxy.Password}"));
                request.Append("Proxy-Authorization: Basic ").Append(credentials).Append("\r\n");
            }
            request.Append("\r\n");

            await stream.WriteAsync(Encoding.ASCII.GetBytes(request.ToString()), ct);

            var statusLine = await ReadHeaderBlockAsync(stream, ct);
            var parts = statusLine.Split(' ');
            var statusCode = parts.Length >= 2 && int.TryParse(parts[1], out var parsed) ? parsed : -1;
            if (statusCode is < 200 or >= 300)
            {
                throw new IOException($"proxy CONNECT rejected ({statusLine})");
            }

            return new OwnedNetworkStream(client, stream);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    // reads through the empty line terminating the CONNECT response headers
    // and returns the status line; leftover header bytes in the stream would
    // corrupt the TLS handshake that follows
    private static async Task<string> ReadHeaderBlockAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new List<byte>(256);
        var single = new byte[1];
        while (buffer.Count < 16384)
        {
            var read = await stream.ReadAsync(single.AsMemory(0, 1), ct);
            if (read == 0)
            {
                break;
            }

            buffer.Add(single[0]);
            var n = buffer.Count;
            if (n >= 4 &&
                buffer[n - 4] == (byte)'\r' && buffer[n - 3] == (byte)'\n' &&
                buffer[n - 2] == (byte)'\r' && buffer[n - 1] == (byte)'\n')
            {
                break;
            }
        }

        var text = Encoding.ASCII.GetString(buffer.ToArray());
        var eol = text.IndexOf("\r\n", StringComparison.Ordinal);
        return eol >= 0 ? text[..eol] : text.TrimEnd('\r', '\n');
    }

    private sealed class OwnedNetworkStream : Stream
    {
        private readonly TcpClient client;
        private readonly NetworkStream inner;

        public OwnedNetworkStream(TcpClient client, NetworkStream inner)
        {
            this.client = client;
            this.inner = inner;
        }

        public override bool CanRead => inner.CanRead;

        public override bool CanSeek => false;

        public override bool CanWrite => inner.CanWrite;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => inner.Flush();

        public override Task FlushAsync(CancellationToken cancellationToken) =>
            inner.FlushAsync(cancellationToken);

        public override int Read(byte[] buffer, int offset, int count) =>
            inner.Read(buffer, offset, count);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            inner.ReadAsync(buffer, offset, count, cancellationToken);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.ReadAsync(buffer, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            inner.Write(buffer, offset, count);

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            inner.WriteAsync(buffer, offset, count, cancellationToken);

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.WriteAsync(buffer, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
                client.Dispose();
            }
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync();
            client.Dispose();
            await base.DisposeAsync();
        }
    }
}
