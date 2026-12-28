#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Transport.WebSockets;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

internal sealed class LoopbackWebSocketPeer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly HttpMessageInvoker _direct = new(new SocketsHttpHandler { UseProxy = false });
    private readonly Dictionary<string, string> _headers = new(StringComparer.OrdinalIgnoreCase);

    internal LoopbackWebSocketPeer()
    {
        _listener.Start();
        var address = (IPEndPoint)_listener.LocalEndpoint;
        Endpoint = new UriBuilder(Uri.UriSchemeWs, address.Address.ToString(), address.Port).Uri;
    }

    internal Uri Endpoint { get; }
    internal WebSocket Socket { get; private set; } = null!;
    internal IReadOnlyDictionary<string, string> Headers => _headers;

    internal ITiebaWebSocketConnection CreateConnection()
        => new ClientWebSocketConnectionFactory(TiebaWebSocketOptions.Default with
        {
            Endpoint = Endpoint,
            HttpInvoker = _direct
        }).CreateConnection();

    internal Task ConnectAsync(ITiebaWebSocketConnection connection, CancellationToken token)
        => Task.WhenAll(AcceptAsync(token), connection.ConnectAsync(token));

    private async Task AcceptAsync(CancellationToken token)
    {
        var socket = await _listener.AcceptSocketAsync(token);
        var stream = new NetworkStream(socket, ownsSocket: true);
        try
        {
            var request = await ReadHandshakeAsync(stream, token);
            foreach (var line in request.Split("\r\n", StringSplitOptions.RemoveEmptyEntries)[1..])
            {
                var colon = line.IndexOf(':', StringComparison.Ordinal);
                _headers.Add(line[..colon], line[(colon + 1)..].Trim());
            }

            var accept = ComputeWebSocketAccept(_headers["Sec-WebSocket-Key"]);
            var protocol = _headers["Sec-WebSocket-Protocol"];
            var response = "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
                           $"Sec-WebSocket-Accept: {accept}\r\nSec-WebSocket-Protocol: {protocol}\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(response), token);
            Socket = WebSocket.CreateFromStream(stream, isServer: true, protocol, TimeSpan.Zero);
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
    }

    [SuppressMessage("Security Hotspot", "S4790:Using weak hashing algorithms is security-sensitive",
        Justification = "RFC 6455 section 4.2.2 requires SHA-1 for the Sec-WebSocket-Accept header in this loopback handshake.")]
    private static string ComputeWebSocketAccept(string clientKey)
    {
        var key = Encoding.ASCII.GetBytes(clientKey + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11");
        return Convert.ToBase64String(CryptographicOperations.HashData(HashAlgorithmName.SHA1, key));
    }

    private static async Task<string> ReadHandshakeAsync(NetworkStream stream, CancellationToken token)
    {
        var buffer = new byte[8192];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length), token);
            if (read == 0) throw new EndOfStreamException();
            length += read;
            if (buffer.AsSpan(0, length).EndsWith("\r\n\r\n"u8))
                return Encoding.ASCII.GetString(buffer, 0, length);
        }

        throw new InvalidDataException("回环 WebSocket 握手超过 8192 字节。");
    }

    public void Dispose()
    {
        Socket?.Dispose();
        _listener.Dispose();
        _direct.Dispose();
    }
}
