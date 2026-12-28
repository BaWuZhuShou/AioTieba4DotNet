#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Transport.Chatrooms;
using Google.Protobuf;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

internal sealed class LoopbackChatroomPeer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly X509Certificate2 _certificate = CreateCertificate();
    private readonly List<(RpcMeta Meta, byte[] Body)> _requests = [];

    internal LoopbackChatroomPeer() => _listener.Start();

    internal int BusinessFrames { get; private set; }
    internal IReadOnlyList<(RpcMeta Meta, byte[] Body)> Requests => _requests;
    internal int TokenClients { get; private set; }
    internal SafeSocketHandle ClientHandle { get; private set; } = null!;

    internal BlcpChatroomSender CreateSender(HttpMessageHandler handler, bool trustCertificate = true)
    {
        var endpoint = (IPEndPoint)_listener.LocalEndpoint;
        var policy = new X509ChainPolicy
        {
            TrustMode = X509ChainTrustMode.CustomRootTrust,
            CustomTrustStore = { _certificate },
            DisableCertificateDownloads = true,
            RevocationMode = X509RevocationMode.NoCheck
        };
        return new BlcpChatroomSender(new ChatroomConnectionOptions(endpoint.Address.ToString(), endpoint.Port)
        {
            CertificateChainPolicy = trustCertificate ? policy : null,
            CreateTcpClient = () =>
            {
                var client = ChatroomConnectionOptions.Default.CreateTcpClient();
                ClientHandle = client.Client.SafeHandle;
                return client;
            },
            CreateTokenClient = () =>
            {
                TokenClients++;
                return new HttpClient(handler);
            }
        });
    }

    internal async Task ExpectCloseAsync(CancellationToken token, bool expectTlsFailure = false)
    {
        using var socket = await _listener.AcceptTcpClientAsync(token);
        using var stream = new SslStream(socket.GetStream());
        try
        {
            await AuthenticateAsync(stream, token);
            await ObserveEndAsync(stream, token);
        }
        catch (AuthenticationException) when (expectTlsFailure)
        {
            // 对端可能在服务器完成握手前拒绝自签证书。
        }
        catch (IOException) when (expectTlsFailure)
        {
            // 部分 TLS 实现通过首个读操作报告客户端的拒绝。
        }
    }

    internal async Task ReplyAsync(Action onHandshake, CancellationToken token)
    {
        using var socket = await _listener.AcceptTcpClientAsync(token);
        using var stream = new SslStream(socket.GetStream());
        await AuthenticateAsync(stream, token);
        var handshake = new RpcData { LcmResponse = new LcmResponse { ErrorMsg = "success" } };
        byte[][] replies = [handshake.ToByteArray(), "{}"u8.ToArray(), "{}"u8.ToArray(), """{"err_code":0}"""u8.ToArray()];
        foreach (var reply in replies)
        {
            var request = await ChatroomFrames.ReadAsync(stream, token);
            _requests.Add(request);
            BusinessFrames++;
            if (_requests.Count == 1) onHandshake();
            var meta = new RpcMeta
            {
                CorrelationId = request.RpcMeta.CorrelationId,
                Response = new RpcResponseMeta { ErrorText = "success" }
            };
            await ChatroomFrames.WriteAsync(stream, meta.ToByteArray(), reply, token);
        }
        await ObserveEndAsync(stream, token);
    }

    private Task AuthenticateAsync(SslStream stream, CancellationToken token) =>
        stream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
        {
            ServerCertificate = _certificate,
            EnabledSslProtocols = SslProtocols.Tls12
        }, token);

    private async Task ObserveEndAsync(Stream stream, CancellationToken token)
    {
        // 应当只读到 EOF。即使额外的帧只写出一个字节，也要报告发送。
        if (await stream.ReadAsync(new byte[1], token) != 0) BusinessFrames++;
    }

    private static X509Certificate2 CreateCertificate()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        var now = DateTimeOffset.UtcNow;
        return request.CreateSelfSigned(now.AddMinutes(-5), now.AddHours(1));
    }

    public void Dispose()
    {
        _listener.Dispose();
        _certificate.Dispose();
    }
}
