using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Xunit;

namespace PCConsole.Tests;

public class WebSocketServerStreamTest
{
    private static X509Certificate2 CreateTestCert()
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=TestHost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        san.AddIpAddress(IPAddress.Loopback);
        req.CertificateExtensions.Add(san.Build());
        var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(1));
        return new X509Certificate2(cert.Export(X509ContentType.Pfx));
    }

    [Fact]
    public async Task TestPlainWebSocketHandshakeAndTransfer()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        var serverTask = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync(cts.Token);
            using var stream = client.GetStream();

            var (isWs, key, remaining) = await ReadHandshakeAsync(stream, cts.Token);
            Assert.True(isWs);
            Assert.NotNull(key);

            var accept = Convert.ToBase64String(SHA1.HashData(Encoding.UTF8.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            var response = $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n";
            await stream.WriteAsync(Encoding.UTF8.GetBytes(response), cts.Token);
            await stream.FlushAsync(cts.Token);

            Stream wsStream = remaining != null && remaining.Length > 0 ? new PrefixedStream(stream, remaining) : stream;
            using var ws = WebSocket.CreateFromStream(wsStream, isServer: true, subProtocol: null, TimeSpan.FromSeconds(10));
            var recBuf = new byte[256];
            var res = await ws.ReceiveAsync(recBuf, cts.Token);
            var msg = Encoding.UTF8.GetString(recBuf, 0, res.Count);

            await ws.SendAsync(Encoding.UTF8.GetBytes("PONG:" + msg), WebSocketMessageType.Text, true, cts.Token);
            await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", cts.Token);
        });

        using var clientWs = new ClientWebSocket();
        await clientWs.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/"), cts.Token);

        await clientWs.SendAsync(Encoding.UTF8.GetBytes("PING_HELLO"), WebSocketMessageType.Text, true, cts.Token);

        var readBuf = new byte[256];
        var receiveRes = await clientWs.ReceiveAsync(readBuf, cts.Token);
        var reply = Encoding.UTF8.GetString(readBuf, 0, receiveRes.Count);

        Assert.Equal("PONG:PING_HELLO", reply);
        await clientWs.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", cts.Token);

        await serverTask;
        listener.Stop();
    }

    [Fact]
    public async Task TestTlsWebSocketHandshakeAndTransfer()
    {
        using var cert = CreateTestCert();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        var serverTask = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync(cts.Token);
            using var stream = client.GetStream();

            // Read 1st byte: 0x16 is TLS
            byte[] firstByte = new byte[1];
            int r = await stream.ReadAsync(firstByte, 0, 1, cts.Token);
            Assert.Equal(1, r);
            Assert.Equal(0x16, firstByte[0]);

            var prefixStream = new PrefixedStream(stream, firstByte);
            var sslStream = new SslStream(prefixStream, leaveInnerStreamOpen: false);
            await sslStream.AuthenticateAsServerAsync(cert, false, SslProtocols.Tls12 | SslProtocols.Tls13, false);

            var (isWs, key, remaining) = await ReadHandshakeAsync(sslStream, cts.Token);
            Assert.True(isWs);
            Assert.NotNull(key);

            var accept = Convert.ToBase64String(SHA1.HashData(Encoding.UTF8.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            var response = $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n";
            await sslStream.WriteAsync(Encoding.UTF8.GetBytes(response), cts.Token);
            await sslStream.FlushAsync(cts.Token);

            Stream wsStream = remaining != null && remaining.Length > 0 ? new PrefixedStream(sslStream, remaining) : sslStream;
            using var ws = WebSocket.CreateFromStream(wsStream, isServer: true, subProtocol: null, TimeSpan.FromSeconds(10));
            var recBuf = new byte[256];
            var res = await ws.ReceiveAsync(recBuf, cts.Token);
            var msg = Encoding.UTF8.GetString(recBuf, 0, res.Count);

            await ws.SendAsync(Encoding.UTF8.GetBytes("SECURE_PONG:" + msg), WebSocketMessageType.Text, true, cts.Token);
            await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", cts.Token);
        });

        using var clientWs = new ClientWebSocket();
        clientWs.Options.RemoteCertificateValidationCallback = (sender, c, chain, errors) => true;
        await clientWs.ConnectAsync(new Uri($"wss://127.0.0.1:{port}/"), cts.Token);

        await clientWs.SendAsync(Encoding.UTF8.GetBytes("SECURE_PING"), WebSocketMessageType.Text, true, cts.Token);

        var readBuf = new byte[256];
        var receiveRes = await clientWs.ReceiveAsync(readBuf, cts.Token);
        var reply = Encoding.UTF8.GetString(readBuf, 0, receiveRes.Count);

        Assert.Equal("SECURE_PONG:SECURE_PING", reply);
        await clientWs.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", cts.Token);

        await serverTask;
        listener.Stop();
    }

    private static async Task<(bool IsWebSocket, string? Key, byte[]? RemainingBytes)> ReadHandshakeAsync(Stream stream, CancellationToken ct)
    {
        var headerBytes = new List<byte>(1024);
        byte[] temp = new byte[1024];
        int headerEnd = -1;

        while (headerEnd == -1)
        {
            int bytesRead = await stream.ReadAsync(temp, 0, temp.Length, ct);
            if (bytesRead == 0) return (false, null, null);

            headerBytes.AddRange(temp.Take(bytesRead));

            for (int i = 0; i <= headerBytes.Count - 4; i++)
            {
                if (headerBytes[i] == 0x0D && headerBytes[i + 1] == 0x0A &&
                    headerBytes[i + 2] == 0x0D && headerBytes[i + 3] == 0x0A)
                {
                    headerEnd = i + 4;
                    break;
                }
            }
        }

        var headerText = Encoding.UTF8.GetString(headerBytes.ToArray(), 0, headerEnd);
        byte[] remaining = headerBytes.Skip(headerEnd).ToArray();

        string? wsKey = null;
        bool isUpgrade = false;

        var lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines)
        {
            if (line.StartsWith("Upgrade:", StringComparison.OrdinalIgnoreCase) &&
                line.IndexOf("websocket", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                isUpgrade = true;
            }
            else if (line.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))
            {
                wsKey = line.Substring("Sec-WebSocket-Key:".Length).Trim();
            }
        }

        return (isUpgrade && !string.IsNullOrEmpty(wsKey), wsKey, remaining);
    }
}

public class PrefixedStream : Stream
{
    private readonly Stream _inner;
    private readonly byte[] _prefix;
    private int _prefixOffset;

    public PrefixedStream(Stream inner, byte[] prefix)
    {
        _inner = inner;
        _prefix = prefix;
    }

    public override bool CanRead => _inner.CanRead;
    public override bool CanSeek => false;
    public override bool CanWrite => _inner.CanWrite;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override void Flush() => _inner.Flush();
    public override Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (_prefixOffset < _prefix.Length)
        {
            int toCopy = Math.Min(count, _prefix.Length - _prefixOffset);
            Buffer.BlockCopy(_prefix, _prefixOffset, buffer, offset, toCopy);
            _prefixOffset += toCopy;
            return toCopy;
        }
        return _inner.Read(buffer, offset, count);
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_prefixOffset < _prefix.Length)
        {
            int toCopy = Math.Min(buffer.Length, _prefix.Length - _prefixOffset);
            _prefix.AsMemory(_prefixOffset, toCopy).CopyTo(buffer);
            _prefixOffset += toCopy;
            return toCopy;
        }
        return await _inner.ReadAsync(buffer, cancellationToken);
    }

    public override void Write(byte[] buffer, int offset, int count) => _inner.Write(buffer, offset, count);
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => _inner.WriteAsync(buffer, offset, count, cancellationToken);
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => _inner.WriteAsync(buffer, cancellationToken);

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    protected override void Dispose(bool disposing)
    {
        if (disposing) _inner.Dispose();
        base.Dispose(disposing);
    }
}
